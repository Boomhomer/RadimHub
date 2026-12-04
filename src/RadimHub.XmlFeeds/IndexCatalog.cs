using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record IndexBudgets
{
    public long InputBytes {get;init;}=2L<<30;
    public long OutputBytes {get;init;}=8L<<30;
    public long Frames {get;init;}=50_000_000;
    public long Records {get;init;}=10_000_000;
    public long Values {get;init;}=100_000_000;
    public long DiskBytes {get;init;}=24L<<30;
    public long DatabaseBytes {get;init;}=24L<<30;
    public int BatchRecords {get;init;}=512;
    public long FreeReserve {get;init;}=128L<<20;
    public int WorkerMiB {get;init;}=256;
    public TimeSpan Total {get;init;}=TimeSpan.FromHours(2);
    public TimeSpan Idle {get;init;}=TimeSpan.FromMinutes(1);
    public TimeSpan ConsumerWait {get;init;}=TimeSpan.FromMinutes(1);
    internal void Validate()
    {
        new AcquisitionLimits{XmlBytes=InputBytes,WorkerMiB=WorkerMiB,WorkerTime=Total,Idle=Idle,Total=ConsumerWait}.Validate();
        if (BatchRecords is <1 or >2048 || DatabaseBytes is <65536 or >(1L<<40) || DiskBytes is <65536 or >(1L<<40) || FreeReserve is <0 or >(1L<<40))
            throw new ArgumentOutOfRangeException(nameof(DiskBytes));
    }
}

public sealed record IndexDefinition(IndexMode Mode,string? RecordPath=null,string[]? Paths=null,
    Guid? RevisionId=null,bool Trigram=false,Guid[]? Fields=null,Guid[]? KeyFields=null);
public sealed record GenerationIdentity(Guid FeedId,Guid GenerationId,Guid? AcquisitionId,string Hash,Guid? RevisionId);
public sealed record GenerationReport(GenerationIdentity Identity,IndexFooter Extraction,long WireBytes,long Frames,
    long EstimatedBytes,long PeakDatabaseBytes,long PeakWalBytes,int Batches)
{
    public RecordChanges Changes {get;init;}=new();
    public long UsedGrowthBytes {get;init;}
    public long ReusableBytes {get;init;}
    public ValueOverflowDiagnostic[]? Overflow {get;init;}
    public long EstimatedGrowthBytes=>Math.Max(0,EstimatedBytes-ReusableBytes);
}

public sealed record RecordChanges(long Unchanged=0,long Modified=0,long Added=0,long Removed=0,long Moved=0,long WrittenValues=0,double DetectionMs=0,double WriteMs=0);

public sealed record IndexObservation(GenerationIdentity Identity,StructureSnapshot Profile,CompatibilityReport? Compatibility);

public enum IndexFailureKind { IncompatibleMapping, InvalidXml, Technical, Canceled }
public sealed record GenerationStatus(long Sequence,GenerationIdentity Identity,IndexDefinition Definition,IndexBudgets Budgets,
    int Algorithm,string State,DateTimeOffset Created,DateTimeOffset? Completed,DateTimeOffset? Activated,long Records,
    long Paths,long Values,string? Diagnostic)
{
    public bool HasVerifiedProfile=>State is "Ready" or "Active" or "Retired";
    public bool HasWarnings=>HasVerifiedProfile && Diagnostic==FeedCatalog.ValuesOmitted;
    public IndexFailureKind? FailureKind=>State switch {
        "Canceled"=>IndexFailureKind.Canceled,
        "Failed" when Diagnostic is "IncompatibleMapping" or "MappedValueLimit"=>IndexFailureKind.IncompatibleMapping,
        "Failed" when Diagnostic=="XmlRejected"=>IndexFailureKind.InvalidXml,
        "Failed"=>IndexFailureKind.Technical,_=>null};
}

public sealed partial class FeedCatalog
{
    private static void MigrateIndex(Session s)=>s.Exec("""
        CREATE TABLE FeedGenerations(
          g INTEGER PRIMARY KEY,id TEXT NOT NULL UNIQUE,feed TEXT NOT NULL REFERENCES Feeds,
          acquisition TEXT REFERENCES FeedAcquisitions(id),hash TEXT NOT NULL REFERENCES Snapshots(hash),
          revision TEXT REFERENCES MappingRevisions(id),mode TEXT NOT NULL,algorithm INTEGER NOT NULL,
          budgets TEXT NOT NULL,definition TEXT NOT NULL,trigram INTEGER NOT NULL,
          state TEXT NOT NULL CHECK(state IN ('Building','Ready','Active','Retired','Failed','Canceled','Deleting','Deleted')),
          owner TEXT,created TEXT NOT NULL,completed TEXT,activated TEXT,diagnostic TEXT,
          records INTEGER NOT NULL DEFAULT 0,paths INTEGER NOT NULL DEFAULT 0,vals INTEGER NOT NULL DEFAULT 0,
          CHECK((state='Building')=(owner IS NOT NULL)));
        CREATE UNIQUE INDEX ActiveFeedGeneration ON FeedGenerations(feed) WHERE state='Active';
        CREATE INDEX GenerationFeed ON FeedGenerations(feed,id);
        CREATE TABLE GenerationPins(session TEXT NOT NULL,g INTEGER NOT NULL REFERENCES FeedGenerations,
          expires INTEGER NOT NULL,PRIMARY KEY(session,g)) WITHOUT ROWID;
        CREATE INDEX PinGeneration ON GenerationPins(g,expires);
        CREATE TABLE StructurePaths(g INTEGER NOT NULL REFERENCES FeedGenerations ON DELETE CASCADE,
          path INTEGER NOT NULL,canonical TEXT NOT NULL,stats TEXT,PRIMARY KEY(g,path),UNIQUE(g,canonical)) WITHOUT ROWID;
        CREATE TABLE Records(g INTEGER NOT NULL,ordinal INTEGER NOT NULL,path INTEGER NOT NULL,occurrence INTEGER NOT NULL,
          detail BLOB NOT NULL,limited INTEGER NOT NULL,PRIMARY KEY(g,ordinal),UNIQUE(g,path,occurrence),
          FOREIGN KEY(g,path) REFERENCES StructurePaths(g,path));
        CREATE TABLE IndexedValues(id INTEGER PRIMARY KEY,g INTEGER NOT NULL,ordinal INTEGER NOT NULL,path INTEGER NOT NULL,
          field TEXT,category TEXT,interpreted INTEGER NOT NULL,text TEXT NOT NULL,folded TEXT NOT NULL,
          FOREIGN KEY(g,ordinal) REFERENCES Records(g,ordinal),FOREIGN KEY(g,path) REFERENCES StructurePaths(g,path));
        CREATE INDEX ValueExact ON IndexedValues(g,text,id);
        CREATE INDEX ValueFolded ON IndexedValues(g,folded,id);
        CREATE INDEX ValueCategory ON IndexedValues(g,category,text,id) WHERE category IS NOT NULL;
        CREATE INDEX ValueField ON IndexedValues(g,field,text,id) WHERE field IS NOT NULL;
        CREATE INDEX ValueRecord ON IndexedValues(g,ordinal,id);
        CREATE INDEX ValuePath ON IndexedValues(g,path,id);
        CREATE VIRTUAL TABLE ValueFTS USING fts5(text,content='',contentless_delete=1,tokenize='unicode61 remove_diacritics 2');
        CREATE VIRTUAL TABLE ValueTrigram USING fts5(text,content='',contentless_delete=1,tokenize='trigram');
        PRAGMA user_version=5;
        """);

    public IReadOnlyList<GenerationStatus> GenerationHistory(Guid feed,long before=long.MaxValue,int limit=50)
    {
        if (limit is <1 or >256) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s=>{
            using var c=s.Command("""
                SELECT g,id,acquisition,hash,revision,definition,budgets,algorithm,state,created,completed,activated,
                  records,paths,vals,diagnostic FROM FeedGenerations WHERE feed=$p0 AND g<$p1 ORDER BY g DESC LIMIT $p2
                """,feed.ToString(),before,limit);
            using var r=c.ExecuteReader();
            var rows=new List<GenerationStatus>();
            while(r.Read()) rows.Add(ReadGeneration(r, feed));
            return rows;
        },false);
    }

    public GenerationStatus? ReadGeneration(Guid feed, Guid generation) => Use(s =>
    {
        using var command = s.Command("""
            SELECT g,id,acquisition,hash,revision,definition,budgets,algorithm,state,created,completed,activated,
                   records,paths,vals,diagnostic FROM FeedGenerations WHERE id=$p0 AND feed=$p1
            """, generation.ToString(), feed.ToString());
        using var row = command.ExecuteReader();
        return row.Read() ? ReadGeneration(row, feed) : null;
    }, false);

    private static GenerationStatus ReadGeneration(SqliteDataReader row, Guid feed) =>
        new(row.GetInt64(0), new(feed, row.GetGuid(1), row.IsDBNull(2) ? null : row.GetGuid(2),
            row.GetString(3), row.IsDBNull(4) ? null : row.GetGuid(4)), Decode<IndexDefinition>(row.GetString(5)), Decode<IndexBudgets>(row.GetString(6)),
            row.GetInt32(7), row.GetString(8), row.GetDateTimeOffset(9), row.IsDBNull(10) ? null : row.GetDateTimeOffset(10),
            row.IsDBNull(11) ? null : row.GetDateTimeOffset(11), row.GetInt64(12), row.GetInt64(13), row.GetInt64(14),
            row.IsDBNull(15) ? null : row.GetString(15));

    /// <summary>Publish a complete index profile to C1 history using the verified generation as the trust boundary.</summary>
    public IndexObservation ObserveGeneration(Guid generation)=>ObserveGeneration(generation,forUpdate:false);

    internal IndexObservation ObserveUpdateGeneration(Guid generation)=>ObserveGeneration(generation,forUpdate:true);

    private IndexObservation ObserveGeneration(Guid generation,bool forUpdate)=>Use(s=>
    {
        using var c=s.Command("""
            SELECT g,feed,acquisition,hash,revision,paths,algorithm FROM FeedGenerations
            WHERE id=$p0 AND state IN ('Ready','Active','Retired')
            """,generation.ToString());
        using var r=c.ExecuteReader();
        if(!r.Read()) throw new InvalidOperationException("VerifiedGenerationRequired");
        var g=r.GetInt64(0);
        var identity=new GenerationIdentity(r.GetGuid(1),generation,r.IsDBNull(2)?null:r.GetGuid(2),r.GetString(3),
            r.IsDBNull(4)?null:r.GetGuid(4));
        // Generation algorithm 1 used profiler 1, including catalogs built before D1.
        int profileAlgorithm=r.GetInt32(6) switch {1 or 2=>1,_=>throw new InvalidDataException("UnknownIndexAlgorithm")};
        if(profileAlgorithm!=SchemaDiff.Algorithm) throw new InvalidDataException("ProfileAlgorithmMismatch");
        var count=r.GetInt32(5);
        r.Close();
        if(forUpdate)
        {
            RequireActive(s,identity.FeedId);
            if(IsProtected(s,generation)) throw new InvalidOperationException("GenerationProtected");
        }
        if(count is <1 or >8192) throw new InvalidDataException("IndexIntegrity");
        var paths=s.Strings("SELECT stats FROM StructurePaths WHERE g=$p0 ORDER BY path LIMIT 8193",g)
            .Select(Decode<PathStatistics>).ToArray();
        if(paths.Length!=count) throw new InvalidDataException("IndexIntegrity");
        var revision=identity.RevisionId is Guid id?Revision(s,id):null;
        var profile=ObserveVerified(s,identity.FeedId,identity.AcquisitionId,identity.Hash,paths,revision);
        CompatibilityReport? compatibility=null;
        if(revision!=null)
        {
            var uris=paths.Select(p=>p.Path.NamespaceUri).ToHashSet();
            var warnings=revision.Plan.Namespaces.Values.Distinct().Where(uri=>!uris.Contains(uri))
                .Select(_=>new CompatibilityIssue("NamespaceNotObserved",Severity.Review,null,1)).ToArray();
            compatibility=new(identity.FeedId,identity.Hash,revision.RevisionId,true,warnings);
        }
        return new IndexObservation(identity,profile,compatibility);
    });

    public Guid? ActiveGeneration(Guid feed)=>Use(s=>s.One("SELECT id FROM FeedGenerations WHERE feed=$p0 AND state='Active'",
        feed.ToString()) is string value?Guid.Parse(value):(Guid?)null,false);

    public void ActivateGeneration(GenerationIdentity identity,Guid? expectedActive,CancellationToken cancellation=default)=>
        Use(s=>Activate(s,identity,expectedActive,cancellation));

    internal static bool Activate(Session s,GenerationIdentity identity,Guid? expectedActive,CancellationToken cancellation,bool reviewed=false,Guid? attempt=null)
    {
        if(!Equals(s.One("SELECT updateAttempt FROM FeedGenerations WHERE id=$p0",identity.GenerationId.ToString()) as string,attempt?.ToString()))
            throw new InvalidOperationException("UpdateAttemptRequired");
        // SPB-07D.4.4.1: no activation for a suspended feed, and an invalidated (protected) generation never becomes current again.
        RequireActive(s,identity.FeedId);
        if(IsProtected(s,identity.GenerationId)) throw new InvalidOperationException("GenerationProtected");
        if(!reviewed && s.One("SELECT 1 FROM UpdateAttempts WHERE result='Review' AND json_extract(report,'$.Candidate')=$p0",identity.GenerationId.ToString())!=null)
            throw new InvalidOperationException("ReviewRequired");
        var current=Read(s,identity.FeedId).LastSuccess;
        string feed=identity.FeedId.ToString();
        if (current==null || current.Hash!=identity.Hash || current.AcquisitionId!=identity.AcquisitionId ||
            !Equals(s.One("SELECT id FROM FeedGenerations WHERE feed=$p0 AND state='Active'",feed),expectedActive?.ToString()))
            throw new InvalidOperationException("ActivationConflict");
        if (identity.RevisionId is Guid revision)
        {
            var mapping=Revision(s,revision);
            if (mapping.FeedId!=identity.FeedId || mapping.Confirmed==null) throw new InvalidOperationException("MappingChanged");
        }
        s.Exec("UPDATE FeedGenerations SET state='Retired' WHERE feed=$p0 AND state='Active'",feed);
        s.Exec("""
            UPDATE FeedGenerations SET state='Active',activated=$p5 WHERE id=$p0 AND feed=$p1 AND hash=$p2
            AND acquisition IS $p3 AND revision IS $p4 AND state='Ready' AND algorithm IN (1,2)
            """,identity.GenerationId.ToString(),feed,identity.Hash,identity.AcquisitionId?.ToString(),
            identity.RevisionId?.ToString(),DateTimeOffset.UtcNow.ToString("O"));
        if (!Equals(s.One("SELECT changes()"),1L)) throw new InvalidOperationException("GenerationNotReady");
        cancellation.ThrowIfCancellationRequested();
        return true;
    }

    // Exclusive handle spans staging and cleanup. Windows releases it on process termination.
    internal FileStream IndexWriterLock()
    {
        string path=Path.Combine(Paths.DirectoryUnder(Root,"staging"),"index-writer.lock");
        Paths.CheckLinks(path);
        return new(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }

    internal void ClearIndexRows(long generation,CancellationToken cancellation=default,Action<Session>? limitWrite=null,Action? onFirstBatchCommitted=null)
    {
        cancellation.ThrowIfCancellationRequested();
        void RequireClearable(Session s)
        {
            if(s.One($"SELECT 1 FROM FeedGenerations f WHERE g=$p0 AND NOT ({NotProtected(s,"f.g")})",generation) is not null)
                throw new InvalidOperationException("GenerationProtected");
            if(s.One("SELECT state FROM FeedGenerations WHERE g=$p0",generation) is not ("Failed" or "Canceled" or "Deleting"))
                throw new InvalidOperationException("GenerationInUseOrMissing");
        }
        while(Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            RequireClearable(s);
            limitWrite?.Invoke(s);
            const string slice="SELECT ordinal FROM Records WHERE g=$p0 ORDER BY ordinal LIMIT 256";
            s.Exec($"""
                INSERT OR IGNORE INTO UnusedBodies
                SELECT r.bodyG,r.bodyOrdinal FROM Records r WHERE r.g=$p0 AND r.ordinal IN ({slice})
                AND NOT EXISTS(SELECT 1 FROM Records held WHERE held.bodyG=r.bodyG AND held.bodyOrdinal=r.bodyOrdinal AND held.g<>r.g)
                """,generation);
            s.Exec("DELETE FROM Records WHERE g=$p0 AND ordinal IN ("+slice+")",generation);
            return (long)s.One("SELECT changes()")!>0;
        }))
        {
            onFirstBatchCommitted?.Invoke();
            onFirstBatchCommitted=null;
        }
        // Older interrupted batches can already have queued shared bodies. Discard those intents without touching FTS.
        while(Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            limitWrite?.Invoke(s);
            s.Exec("""
                DELETE FROM UnusedBodies WHERE (g,ordinal) IN (
                    SELECT b.g,b.ordinal FROM UnusedBodies b WHERE EXISTS(
                        SELECT 1 FROM Records r WHERE r.bodyG=b.g AND r.bodyOrdinal=b.ordinal) LIMIT 2048)
                """);
            return Equals(s.One("SELECT changes()"),2048L);
        })) {}
        while(Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            limitWrite?.Invoke(s);
            s.Exec("CREATE TEMP TABLE garbage(g,ordinal,PRIMARY KEY(g,ordinal)) WITHOUT ROWID");
            s.Exec($"INSERT INTO garbage SELECT b.g,b.ordinal FROM UnusedBodies b WHERE {NotProtected(s,"b.g")} LIMIT 64");
            if(Equals(s.One("SELECT changes()"),0L)) return false;
            s.Exec("DELETE FROM UnusedBodies WHERE (g,ordinal) IN garbage");
            s.Exec("DELETE FROM garbage WHERE EXISTS(SELECT 1 FROM Records r WHERE r.bodyG=garbage.g AND r.bodyOrdinal=garbage.ordinal)");
            const string values="SELECT v.id FROM garbage b CROSS JOIN IndexedValues v INDEXED BY ValueRecord ON v.g=b.g AND v.ordinal=b.ordinal";
            s.Exec("DELETE FROM ValueFTS WHERE rowid IN ("+values+")");
            s.Exec("DELETE FROM ValueTrigram WHERE rowid IN ("+values+")");
            s.Exec("DELETE FROM IndexedValues WHERE id IN ("+values+")");
            s.Exec("DELETE FROM IndexBodies WHERE (g,ordinal) IN garbage");
            s.Exec("""
                DELETE FROM StructurePaths WHERE g IN (SELECT g FROM garbage)
                AND g IN (SELECT g FROM FeedGenerations WHERE state='Deleted')
                AND NOT EXISTS(SELECT 1 FROM IndexBodies b WHERE b.g=StructurePaths.g)
                """);
            return true;
        })) {}
        Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            RequireClearable(s);
            limitWrite?.Invoke(s);
            s.Exec("DELETE FROM GenerationOrigins WHERE g=$p0",generation);
            s.Exec("DELETE FROM GenerationValueOverflow WHERE g=$p0 AND EXISTS(SELECT 1 FROM FeedGenerations WHERE g=$p0 AND state='Deleting')",generation);
            s.Exec("DELETE FROM StructurePaths WHERE g=$p0 AND NOT EXISTS(SELECT 1 FROM IndexBodies WHERE g=$p0)",generation);
            s.Exec("UPDATE FeedGenerations SET state='Deleted' WHERE g=$p0 AND state='Deleting'",generation);
            return true;
        });
    }

    public void RecoverIndex(CancellationToken cancellation=default)
    {
        for(int attempt=0;;attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            FileStream lease;
            try {lease=IndexWriterLock();}
            catch(IOException e) when((e.HResult&65535) is 32 or 33 && attempt<5)
            {
                cancellation.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(100<<attempt));
                continue;
            }
            using(lease) RecoverIndexUnderLock(cancellation);
            return;
        }
    }
    internal void RecoverIndexUnderLock(CancellationToken cancellation,Action<Session>? limitWrite=null)
    {
        Use(s=>{
            limitWrite?.Invoke(s);
            s.PinExec("DELETE FROM GenerationPins WHERE expires<=unixepoch()");
            s.Exec($"""
                UPDATE FeedGenerations AS f SET state='Failed',owner=NULL,diagnostic='Interrupted',completed=$p0
                WHERE state='Building' AND owner IS NOT NULL AND {NotProtected(s,"f.g")}
                """,DateTimeOffset.UtcNow.ToString("O"));
            return true;
        });
        while (Use(s=>s.One($"""
            SELECT g FROM FeedGenerations f WHERE (state='Deleting' OR
            (state IN ('Failed','Canceled') AND EXISTS(SELECT 1 FROM StructurePaths p WHERE p.g=f.g)))
            AND {NotProtected(s,"f.g")} LIMIT 1
            """),false) is long g)
        {
            cancellation.ThrowIfCancellationRequested();
            try {ClearIndexRows(g,cancellation,limitWrite);}
            catch(InvalidOperationException e) when(e.Message=="GenerationProtected") {}
        }
    }
    public void DeleteGeneration(Guid generation)
    {
        using var lease=IndexWriterLock();
        DeleteGenerationUnderLock(generation);
    }
    internal void DeleteGenerationUnderLock(Guid generation,CancellationToken cancellation=default,
        Action<Session>? limitWrite=null,Action? onFirstBatchCommitted=null)
    {
        cancellation.ThrowIfCancellationRequested();
        var g=Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            limitWrite?.Invoke(s);
            s.PinExec("DELETE FROM GenerationPins WHERE expires<=unixepoch()");
            var key=s.One($"""
                SELECT g FROM FeedGenerations f WHERE id=$p0 AND state IN ('Retired','Ready','Failed','Canceled')
                AND {NotProtected(s,"f.g")} AND {NotSuspended(s,"f.feed")}
                AND NOT EXISTS(SELECT 1 FROM GenerationPins p WHERE p.g=f.g)
                AND NOT EXISTS(SELECT 1 FROM UpdateAttempts a WHERE a.feed=f.feed AND (a.result='Running' OR (a.result='Review' AND json_extract(a.report,'$.Candidate')=f.id
                    AND EXISTS(SELECT 1 FROM Feeds q WHERE q.id=f.feed AND q.revision=json_extract(a.report,'$.Revision')
                        AND json_extract(q.success,'$.AcquisitionId') IS f.acquisition))))
                """,generation.ToString());
            if (key is not long found) throw new InvalidOperationException("GenerationInUseOrMissing");
            s.Exec("UPDATE FeedGenerations SET state='Deleting' WHERE g=$p0",found);
            return found;
        });
        ClearIndexRows(g,cancellation,limitWrite,onFirstBatchCommitted);
    }
}
