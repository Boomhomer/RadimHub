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
    Guid? RevisionId=null,bool Trigram=false,Guid[]? Fields=null);
public sealed record GenerationIdentity(Guid FeedId,Guid GenerationId,Guid? AcquisitionId,string Hash,Guid? RevisionId);
public sealed record GenerationReport(GenerationIdentity Identity,IndexFooter Extraction,long WireBytes,long Frames,
    long EstimatedBytes,long PeakDatabaseBytes,long PeakWalBytes,int Batches)
{
    public long ReusableBytes {get;init;}
    public long EstimatedGrowthBytes=>Math.Max(0,EstimatedBytes-ReusableBytes);
}

public sealed record IndexObservation(GenerationIdentity Identity,StructureSnapshot Profile,CompatibilityReport? Compatibility);

public enum IndexFailureKind { IncompatibleMapping, InvalidXml, Technical, Canceled }
public sealed record GenerationStatus(long Sequence,GenerationIdentity Identity,IndexDefinition Definition,IndexBudgets Budgets,
    int Algorithm,string State,DateTimeOffset Created,DateTimeOffset? Completed,DateTimeOffset? Activated,long Records,
    long Paths,long Values,string? Diagnostic)
{
    public bool HasVerifiedProfile=>State is "Ready" or "Active" or "Retired";
    public IndexFailureKind? FailureKind=>State switch {
        "Canceled"=>IndexFailureKind.Canceled,
        "Failed" when Diagnostic=="IncompatibleMapping"=>IndexFailureKind.IncompatibleMapping,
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
            while(r.Read()) rows.Add(new(r.GetInt64(0),new(feed,r.GetGuid(1),r.IsDBNull(2)?null:r.GetGuid(2),
                r.GetString(3),r.IsDBNull(4)?null:r.GetGuid(4)),Decode<IndexDefinition>(r.GetString(5)),Decode<IndexBudgets>(r.GetString(6)),
                r.GetInt32(7),r.GetString(8),r.GetDateTimeOffset(9),r.IsDBNull(10)?null:r.GetDateTimeOffset(10),
                r.IsDBNull(11)?null:r.GetDateTimeOffset(11),r.GetInt64(12),r.GetInt64(13),r.GetInt64(14),r.IsDBNull(15)?null:r.GetString(15)));
            return rows;
        },false);
    }

    /// <summary>Publish a complete index profile to C1 history using the verified generation as the trust boundary.</summary>
    public IndexObservation ObserveGeneration(Guid generation)=>Use(s=>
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
        int profileAlgorithm=r.GetInt32(6) switch {1=>1,_=>throw new InvalidDataException("UnknownIndexAlgorithm")};
        if(profileAlgorithm!=SchemaDiff.Algorithm) throw new InvalidDataException("ProfileAlgorithmMismatch");
        var count=r.GetInt32(5);
        r.Close();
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

    public void ActivateGeneration(GenerationIdentity identity,Guid? expectedActive,CancellationToken cancellation=default)=>Use(s=>
    {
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
            AND acquisition IS $p3 AND revision IS $p4 AND state='Ready' AND algorithm=1
            """,identity.GenerationId.ToString(),feed,identity.Hash,identity.AcquisitionId?.ToString(),
            identity.RevisionId?.ToString(),DateTimeOffset.UtcNow.ToString("O"));
        if (!Equals(s.One("SELECT changes()"),1L)) throw new InvalidOperationException("GenerationNotReady");
        cancellation.ThrowIfCancellationRequested();
        return true;
    });

    // Exclusive handle spans staging and cleanup. Windows releases it on process termination.
    internal FileStream IndexWriterLock()
    {
        string path=Path.Combine(Paths.DirectoryUnder(Root,"staging"),"index-writer.lock");
        Paths.CheckLinks(path);
        return new(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }

    internal void ClearIndexRows(long generation,CancellationToken cancellation=default,Action<Session>? limitWrite=null)
    {
        if (Use(s=>s.One("SELECT state FROM FeedGenerations WHERE g=$p0",generation),false) is not ("Failed" or "Canceled" or "Deleting"))
            throw new InvalidOperationException("GenerationInUseOrMissing");
        while (Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            limitWrite?.Invoke(s);
            // Rowids of a generation need not be contiguous. Take only owned IDs.
            var ids="SELECT id FROM IndexedValues WHERE g=$p0 ORDER BY ordinal,id LIMIT 2048";
            s.Exec("DELETE FROM ValueFTS WHERE rowid IN ("+ids+")",generation);
            s.Exec("DELETE FROM ValueTrigram WHERE rowid IN ("+ids+")",generation);
            s.Exec("DELETE FROM IndexedValues WHERE id IN ("+ids+")",generation);
            return (long)s.One("SELECT changes()")!>0;
        })) { }
        while (Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            limitWrite?.Invoke(s);
            s.Exec("DELETE FROM Records WHERE g=$p0 AND ordinal IN (SELECT ordinal FROM Records WHERE g=$p0 LIMIT 2048)",generation);
            return (long)s.One("SELECT changes()")!>0;
        })) { }
        Use(s=>{
            limitWrite?.Invoke(s);
            s.Exec("DELETE FROM StructurePaths WHERE g=$p0",generation);
            s.Exec("UPDATE FeedGenerations SET state='Deleted' WHERE g=$p0 AND state='Deleting'",generation);
            return true;
        });
    }

    public void RecoverIndex(CancellationToken cancellation=default)
    {
        using var lease=IndexWriterLock();
        RecoverIndexUnderLock(cancellation);
    }
    internal void RecoverIndexUnderLock(CancellationToken cancellation,Action<Session>? limitWrite=null)
    {
        Use(s=>{
            limitWrite?.Invoke(s);
            s.Exec("DELETE FROM GenerationPins WHERE expires<=unixepoch()");
            s.Exec("""
                UPDATE FeedGenerations SET state='Failed',owner=NULL,diagnostic='Interrupted',completed=$p0
                WHERE state='Building' AND owner IS NOT NULL
                """,DateTimeOffset.UtcNow.ToString("O"));
            return true;
        });
        while (Use(s=>s.One("""
            SELECT g FROM FeedGenerations f WHERE state='Deleting' OR
            (state IN ('Failed','Canceled') AND EXISTS(SELECT 1 FROM StructurePaths p WHERE p.g=f.g)) LIMIT 1
            """),false) is long g) ClearIndexRows(g,cancellation,limitWrite);
    }
    public void DeleteGeneration(Guid generation)
    {
        using var lease=IndexWriterLock();
        var g=Use(s=>{
            s.Exec("DELETE FROM GenerationPins WHERE expires<=unixepoch()");
            var key=s.One("""
                SELECT g FROM FeedGenerations f WHERE id=$p0 AND state IN ('Retired','Ready','Failed','Canceled')
                AND NOT EXISTS(SELECT 1 FROM GenerationPins p WHERE p.g=f.g)
                """,generation.ToString());
            if (key is not long found) throw new InvalidOperationException("GenerationInUseOrMissing");
            s.Exec("UPDATE FeedGenerations SET state='Deleting' WHERE g=$p0",found);
            return found;
        });
        ClearIndexRows(g);
    }
}
