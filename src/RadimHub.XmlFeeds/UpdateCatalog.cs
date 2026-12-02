using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    private static void MigrateUpdates(Session s)=>s.Exec("""
        ALTER TABLE Records RENAME TO IndexBodies;
        CREATE TABLE Records(g INTEGER NOT NULL REFERENCES FeedGenerations,ordinal INTEGER NOT NULL,
            path INTEGER NOT NULL,occurrence INTEGER NOT NULL,bodyG INTEGER NOT NULL,bodyOrdinal INTEGER NOT NULL,
            detailOverride BLOB,contentHash TEXT,recordKey TEXT,priorOrdinal INTEGER,
            PRIMARY KEY(g,ordinal),UNIQUE(g,path,occurrence),UNIQUE(g,bodyG,bodyOrdinal),
            FOREIGN KEY(g,path) REFERENCES StructurePaths(g,path),
            FOREIGN KEY(bodyG,bodyOrdinal) REFERENCES IndexBodies(g,ordinal)) WITHOUT ROWID;
        INSERT INTO Records SELECT g,ordinal,path,occurrence,g,ordinal,NULL,NULL,NULL,NULL FROM IndexBodies;
        CREATE INDEX MembersByBody ON Records(bodyG,bodyOrdinal);
        CREATE INDEX MembersByHash ON Records(g,contentHash,ordinal);
        CREATE INDEX MatchedOrdinals ON Records(g,contentHash,priorOrdinal);
        CREATE INDEX MembersByKey ON Records(g,recordKey);
        CREATE TABLE GenerationOrigins(g INTEGER NOT NULL REFERENCES FeedGenerations ON DELETE CASCADE,
            origin INTEGER NOT NULL REFERENCES FeedGenerations, PRIMARY KEY(g,origin)) WITHOUT ROWID;
        INSERT INTO GenerationOrigins SELECT DISTINCT g,bodyG FROM Records;
        CREATE TABLE UnusedBodies(g INTEGER NOT NULL,ordinal INTEGER NOT NULL,PRIMARY KEY(g,ordinal)) WITHOUT ROWID;
        CREATE TABLE GenerationCosts(g INTEGER PRIMARY KEY REFERENCES FeedGenerations ON DELETE CASCADE,
            bytes INTEGER NOT NULL,usedGrowth INTEGER NOT NULL,rebuilt INTEGER NOT NULL,basis INTEGER NOT NULL,lookupMs REAL NOT NULL,writeMs REAL NOT NULL);
        CREATE TABLE UpdatePolicies(feed TEXT PRIMARY KEY REFERENCES Feeds ON DELETE CASCADE,policy TEXT NOT NULL);
        CREATE TABLE UpdateAttempts(id TEXT PRIMARY KEY,feed TEXT NOT NULL REFERENCES Feeds ON DELETE CASCADE,
            started TEXT NOT NULL,ended TEXT,result TEXT NOT NULL,report TEXT NOT NULL);
        ALTER TABLE FeedGenerations ADD COLUMN updateAttempt TEXT REFERENCES UpdateAttempts(id);
        CREATE INDEX AttemptsByFeed ON UpdateAttempts(feed,started);
        CREATE TABLE SnapshotFiles(hash TEXT PRIMARY KEY REFERENCES Snapshots,identity TEXT,state TEXT NOT NULL);
        PRAGMA user_version=6;
        """);

    internal bool PreferReuse(Guid feed,IndexDefinition definition,IndexBudgets budget)=>Use(s=>{
        const string compatible=" FROM GenerationCosts c JOIN FeedGenerations f ON f.g=c.g WHERE f.feed=$p0 AND f.definition=$p1 AND f.algorithm=2";
        object?[] args=[feed.ToString(),Pack(definition)];
        using var full=s.Command("SELECT c.writeMs,c.usedGrowth,f.vals"+compatible+" AND c.basis=0 AND f.vals>0 ORDER BY c.g DESC LIMIT 1",args);
        using var fr=full.ExecuteReader();
        if(!fr.Read()) return true;
        double msPerValue=fr.GetDouble(0)/fr.GetInt64(2);
        long growth=fr.GetInt64(1);
        fr.Close();
        long size=(long)s.One("PRAGMA page_size")!, pages=(long)s.One("PRAGMA page_count")!, free=(long)s.One("PRAGMA freelist_count")!;
        long diskFree=new DriveInfo(Path.GetPathRoot(Root)!).AvailableFreeSpace-budget.FreeReserve;
        if(growth>Math.Min(budget.DatabaseBytes-(pages-free)*size,diskFree+free*size)) return true;
        using var inc=s.Command("SELECT c.lookupMs,f.vals-c.rebuilt"+compatible+" AND c.basis<>0 ORDER BY c.g DESC LIMIT 1",args);
        using var ir=inc.ExecuteReader();
        return !ir.Read() || ir.GetInt64(1)*msPerValue>ir.GetDouble(0);
    },false);

    internal static bool HasIndex(Session s,long g,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        SQLitePCL.raw.sqlite3_progress_handler(s.Db.Handle,2048,_=>cancellation.IsCancellationRequested?1:0,null);
        try {return CheckIndex(s,g);}
        catch(SqliteException) when(cancellation.IsCancellationRequested){throw new OperationCanceledException(cancellation);}
        finally {SQLitePCL.raw.sqlite3_progress_handler(s.Db.Handle,0,null,null);}
    }
    private static bool CheckIndex(Session s,long g)
    {
        using var c=s.Command("""
            SELECT f.records>0 AND f.paths>0 AND f.records=(SELECT count(*) FROM Records WHERE g=f.g)
                AND NOT EXISTS(SELECT 1 FROM Records r WHERE r.g=f.g AND NOT EXISTS(
                    SELECT 1 FROM GenerationOrigins o WHERE o.g=f.g AND o.origin=r.bodyG))
                AND f.paths=(SELECT count(*) FROM StructurePaths WHERE g=f.g AND stats IS NOT NULL)
                AND f.vals=(SELECT count(*) FROM Records r JOIN IndexedValues v ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal
                    JOIN ValueFTS ft ON ft.rowid=v.id WHERE r.g=f.g)
                AND (f.trigram=0 OR f.vals=(SELECT count(*) FROM Records r JOIN IndexedValues v ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal
                    JOIN ValueTrigram ft ON ft.rowid=v.id WHERE r.g=f.g))
                AND f.vals=(SELECT count(*) FROM Records r JOIN IndexedValues v ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal WHERE r.g=f.g)
            FROM FeedGenerations f WHERE f.g=$p0 AND f.state IN ('Ready','Active','Retired')
            """,g);
        return Equals(c.ExecuteScalar(),1L);
    }
}
