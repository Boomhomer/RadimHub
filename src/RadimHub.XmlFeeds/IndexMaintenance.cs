using System.Security.Cryptography;

namespace RadimHub.XmlFeeds;

public sealed record MaintenanceResult(int Generations,int Snapshots,long ReleasedCacheBytes,int Busy,int WalPages,int Checkpointed);

public sealed partial class FeedCatalog
{
    internal async Task<MaintenanceResult> MaintainAsync(Guid feed,RetentionPolicy policy,FeedAcquirer acquisition,CancellationToken ct,
        Action? onFirstBatchCommitted=null,bool includeUnregisteredSnapshots=false)
    {
        using var publishing=await acquisition.Lock(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        using var writing=IndexWriterLock();
        var drive=new DriveInfo(Path.GetPathRoot(Root)!);
        void CheckDisk()
        {
            if(drive.AvailableFreeSpace<UpdateRunner.AuditReserveBytes)
                throw new InvalidDataException("MaintenanceDiskBudget");
        }
        int generations=0,snapshots=0;
        long released=0;
        var cutoff=DateTimeOffset.UtcNow.AddDays(-policy.Days).ToString("O");
        // Validated XML may be shared by several feeds. Never use the directory listing as an ownership manifest.
        long occupied=Use(s=>(long)s.One("""
            SELECT coalesce(sum(bytes),0) FROM Snapshots s LEFT JOIN SnapshotFiles b ON b.hash=s.hash WHERE b.state IS NOT 'Missing'
            """)!,false);
        var candidates=Use(s=>s.Strings($"""
            WITH ranked AS (SELECT g,id,state,created,row_number() OVER(ORDER BY g DESC) AS n FROM FeedGenerations
                WHERE feed=$p0 AND state IN ('Active','Ready','Retired') AND {NotSuspended(s,"feed")})
            SELECT id FROM ranked r WHERE (state='Retired' AND (n>$p1 OR created<$p2 OR $p3)
            OR state='Ready' AND EXISTS(SELECT 1 FROM FeedGenerations f JOIN UpdateAttempts a ON a.id=f.updateAttempt
                WHERE f.g=r.g AND (a.result IN ('Stale','Failed','Canceled') OR a.result='Review'
                    AND NOT EXISTS(SELECT 1 FROM Feeds q WHERE q.id=f.feed AND q.revision=json_extract(a.report,'$.Revision')
                        AND json_extract(q.success,'$.AcquisitionId') IS f.acquisition))))
            AND NOT EXISTS(SELECT 1 FROM GenerationPins p WHERE p.g=r.g AND expires>unixepoch())
            AND {NotProtected(s,"r.g")}
            """,feed.ToString(),policy.Generations,cutoff,occupied>policy.CacheBytes),false);
        foreach(string id in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try {DeleteGenerationUnderLock(Guid.Parse(id),ct,_=>CheckDisk(),onFirstBatchCommitted);generations++;}
            catch(InvalidOperationException e) when(e.Message is "GenerationInUseOrMissing" or "GenerationProtected") {}
        }
        // Only an acquisition with an attested publication handle establishes file ownership.
        var hashes=Use(s=>s.Strings($"""
            SELECT b.hash FROM SnapshotFiles b WHERE b.state!='Missing' AND {MayDeleteSnapshot(s)}
            AND (b.state='Deleting' OR EXISTS(SELECT 1 FROM FeedAcquisitions a WHERE a.feed=$p0 AND a.hash=b.hash)
                OR $p3 AND NOT EXISTS(SELECT 1 FROM FeedAcquisitions a WHERE a.hash=b.hash))
            AND (b.state='Deleting' OR $p1 OR NOT EXISTS(SELECT 1 FROM FeedAcquisitions a WHERE a.hash=b.hash AND a.acquired>=$p2)
                OR EXISTS(SELECT 1 FROM FeedGenerations f WHERE f.hash=b.hash AND f.state='Deleted'))
            AND {NotSuspended(s,"$p0")}
            """,feed.ToString(),occupied>policy.CacheBytes,cutoff,includeUnregisteredSnapshots),false);
        foreach(string hash in hashes)
        {
            ct.ThrowIfCancellationRequested();
            if(hash.Length!=64 || !hash.All(char.IsAsciiHexDigit)) throw new InvalidDataException("SnapshotId");
            CheckDisk();
            string path=Path.Combine(Paths.DirectoryUnder(Root,"snapshots"),hash+".xml");
            FileStream? candidate;
            try { candidate=WorkJournal.Open(path,mutable:true); }
            catch(IOException error) when(error.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode:32 or 33 })
            {
                // A reader (including the viewer) owns a read-only handle. Leave the snapshot published.
                continue;
            }
            using var file=candidate;
            string? identity=Use(s=>{
                s.Exec($"UPDATE SnapshotFiles AS b SET state='Deleting' WHERE hash=$p0 AND {MayDeleteSnapshot(s)} AND {NotSuspended(s,"$p1")}",
                    hash,feed.ToString());
                return Equals(s.One("SELECT changes()"),1L)?s.One("SELECT identity FROM SnapshotFiles WHERE hash=$p0",hash) as string:null;
            });
            if(identity==null) continue;
            if(file!=null)
            {
                if(WorkJournal.Identity(file)!=identity || Convert.ToHexString(await SHA256.HashDataAsync(file,ct))!=hash)
                    throw new InvalidDataException("SnapshotOwnershipChanged");
            }
            long length=file?.Length??0;
            if(Use(s=>{
                ct.ThrowIfCancellationRequested();
                // Hashing can take time. Recheck under the SQLite write lock before deleting the verified handle.
                if(s.One($"SELECT 1 FROM SnapshotFiles b WHERE hash=$p0 AND {MayDeleteSnapshot(s)} AND {NotSuspended(s,"$p1")}",
                        hash,feed.ToString()) is null)
                {
                    if(file!=null) s.Exec("UPDATE SnapshotFiles SET state='Available' WHERE hash=$p0 AND identity=$p1",hash,identity);
                    return false;
                }
                if(file!=null) WorkJournal.Delete(file);
                s.Exec("UPDATE SnapshotFiles SET state='Missing' WHERE hash=$p0 AND identity=$p1",hash,identity);
                return true;
            }))
            {
                released+=length;
                snapshots++;
            }
        }
        ct.ThrowIfCancellationRequested();
        using var session=OpenIndexSession();
        using var c=session.Command("PRAGMA wal_checkpoint(PASSIVE)");
        using var r=c.ExecuteReader();
        if(!r.Read()) throw new InvalidOperationException("CheckpointUnavailable");
        return new(generations,snapshots,released,r.GetInt32(0),r.GetInt32(1),r.GetInt32(2));
    }

    private static string MayDeleteSnapshot(Session s)
    {
        const string unreferenced="""
            NOT EXISTS(SELECT 1 FROM Feeds WHERE snapshot=b.hash) AND NOT EXISTS(SELECT 1 FROM Validators WHERE hash=b.hash)
            AND NOT EXISTS(SELECT 1 FROM WorkFiles WHERE hash=b.hash)
            AND NOT EXISTS(SELECT 1 FROM UpdateAttempts WHERE result='Running' AND json_extract(report,'$.Hash')=b.hash)
            AND NOT EXISTS(SELECT 1 FROM FeedGenerations g WHERE g.hash=b.hash AND
                (g.state IN ('Active','Ready','Building','Retired') OR EXISTS(SELECT 1 FROM GenerationPins p WHERE p.g=g.g AND expires>unixepoch())))
            """;
        if(!HasRestoreState(s)) return unreferenced;
        RequireSchemaTable(s, "GenerationProtectedSnapshots", ProtectedSnapshotTable);
        return unreferenced+$"""

            AND NOT EXISTS(SELECT 1 FROM GenerationProtectedSnapshots p WHERE p.hash=b.hash)
            AND NOT EXISTS(SELECT 1 FROM FeedGenerations f WHERE f.hash=b.hash AND f.g IN ({ProtectedGenerationsSql}))
            AND NOT EXISTS(SELECT 1 FROM FeedAcquisitions a WHERE a.hash=b.hash AND a.feed IN ({SuspendedFeedsSql}))
            """;
    }
}
