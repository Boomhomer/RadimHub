namespace RadimHub.XmlFeeds;

public sealed record StructureObservation(Guid FeedId,Guid AcquisitionId,long Sequence,DateTimeOffset AcquiredAt,
    string Hash,int Algorithm,Guid StructureId,DateTimeOffset ObservedAt,Guid[] Revisions);

public sealed partial class FeedCatalog
{
    private static void MigrateObservations(Session s)=>s.Exec("""
        CREATE TABLE FeedAcquisitions(id TEXT PRIMARY KEY,feed TEXT NOT NULL REFERENCES Feeds ON DELETE CASCADE,
            sequence INTEGER NOT NULL CHECK(typeof(sequence)='integer' AND sequence>0),hash TEXT NOT NULL,acquired TEXT NOT NULL,UNIQUE(feed,sequence));
        CREATE TABLE StructureObservations(acquisition TEXT NOT NULL REFERENCES FeedAcquisitions ON DELETE CASCADE,algorithm INTEGER NOT NULL,
            structure TEXT NOT NULL REFERENCES StructureHistory ON DELETE CASCADE,observed TEXT NOT NULL,PRIMARY KEY(acquisition,algorithm));
        CREATE TABLE ObservationRevisions(acquisition TEXT NOT NULL,algorithm INTEGER NOT NULL,revision TEXT NOT NULL REFERENCES MappingRevisions ON DELETE CASCADE,
            PRIMARY KEY(acquisition,algorithm,revision),FOREIGN KEY(acquisition,algorithm) REFERENCES StructureObservations ON DELETE CASCADE);
        CREATE TABLE ObservationChanges(acquisition TEXT NOT NULL,algorithm INTEGER NOT NULL,context TEXT NOT NULL,definition TEXT NOT NULL,
            PRIMARY KEY(acquisition,algorithm,context),FOREIGN KEY(acquisition,algorithm) REFERENCES StructureObservations ON DELETE CASCADE);
        PRAGMA user_version=4;
        """);

    private static StructureObservation[] ReadObservations(Session s,Guid? feed)
    {
        using var cmd=s.Command("""
            SELECT a.feed,a.id,a.sequence,a.acquired,a.hash,o.algorithm,o.structure,o.observed
            FROM FeedAcquisitions a JOIN StructureObservations o ON o.acquisition=a.id
            WHERE ($p0 IS NULL OR a.feed=$p0) ORDER BY a.feed,a.sequence,o.algorithm
            """,feed?.ToString());
        var rows=new List<StructureObservation>();
        using(var r=cmd.ExecuteReader())
            while(r.Read()) rows.Add(new(Guid.Parse(r.GetString(0)),Guid.Parse(r.GetString(1)),r.GetInt64(2),
                DateTimeOffset.Parse(r.GetString(3)),r.GetString(4),r.GetInt32(5),Guid.Parse(r.GetString(6)),
                DateTimeOffset.Parse(r.GetString(7)),[]));
        return rows.Select(row=>row with {Revisions=Contexts(s,row.AcquisitionId.ToString(),row.Algorithm).Select(Guid.Parse).ToArray()}).ToArray();
    }

    public IReadOnlyList<StructureObservation> Observations(params Guid[] feeds)=>Use(s=>feeds.Distinct()
        .SelectMany(feed=>ReadObservations(s,feed)).ToArray(),false);

    private static List<string> Contexts(Session s,string acquisition,int algorithm)=>s.Strings("""
        SELECT revision FROM ObservationRevisions WHERE acquisition=$p0 AND algorithm=$p1 ORDER BY revision
        """,acquisition,algorithm);

    private static void ObserveAcquisition(Session s,Guid receipt,StructureSnapshot profile,Guid? revision,
        DateTimeOffset? importedAt=null)
    {
        string id=receipt.ToString(),feed=profile.FeedId.ToString(),structure=profile.Id.ToString();
        int algorithm=profile.Algorithm;
        var order=s.One("SELECT sequence FROM FeedAcquisitions WHERE id=$p0 AND feed=$p1 AND hash=$p2",id,feed,profile.Hash);
        if(order is not long sequence) throw new InvalidDataException("AcquisitionIdentity");
        s.Exec("""
            INSERT INTO StructureObservations VALUES($p0,$p1,$p2,$p3) ON CONFLICT(acquisition,algorithm) DO NOTHING
            """,id,algorithm,structure,(importedAt??DateTimeOffset.UtcNow).ToString("O"));
        bool inserted=(long)s.One("SELECT changes()")! ==1;
        if(!inserted)
        {
            Policy.Check(Equals(s.One("SELECT structure FROM StructureObservations WHERE acquisition=$p0 AND algorithm=$p1",id,algorithm),structure));
            if(importedAt!=null) Policy.Check(Equals(s.One("SELECT observed FROM StructureObservations WHERE acquisition=$p0 AND algorithm=$p1",
                id,algorithm),importedAt.Value.ToString("O")));
        }
        bool newContext=false;
        if(revision!=null)
        {
            Policy.Check(Revision(s,revision.Value).FeedId==profile.FeedId);
            s.Exec("INSERT INTO ObservationRevisions VALUES($p0,$p1,$p2) ON CONFLICT DO NOTHING",id,algorithm,revision.ToString());
            newContext=(long)s.One("SELECT changes()")! ==1;
        }
        if(!inserted && !newContext) return;
        RebuildIncoming(s,id,sequence,profile);
        if(!inserted) return;
        // Inserting a late observation replaces only the successor's previous edge.
        using var cmd=s.Command("""
            SELECT a.id,a.sequence,o.structure FROM FeedAcquisitions a JOIN StructureObservations o ON o.acquisition=a.id
            WHERE a.feed=$p0 AND o.algorithm=$p1 AND a.sequence>$p2 ORDER BY a.sequence LIMIT 1
            """,feed,algorithm,sequence);
        using var reader=cmd.ExecuteReader();
        if(!reader.Read()) return;
        string next=reader.GetString(0);
        long nextSequence=reader.GetInt64(1);
        Guid nextStructure=Guid.Parse(reader.GetString(2));
        reader.Close();
        RebuildIncoming(s,next,nextSequence,Snapshot(s,nextStructure));
    }

    private static void RebuildIncoming(Session s,string id,long sequence,StructureSnapshot profile)
    {
        s.Exec("DELETE FROM ObservationChanges WHERE acquisition=$p0 AND algorithm=$p1",id,profile.Algorithm);
        using var cmd=s.Command("""
            SELECT a.id,o.structure FROM FeedAcquisitions a JOIN StructureObservations o ON o.acquisition=a.id
            WHERE a.feed=$p0 AND o.algorithm=$p1 AND a.sequence<$p2 ORDER BY a.sequence DESC LIMIT 1
            """,profile.FeedId.ToString(),profile.Algorithm,sequence);
        using var reader=cmd.ExecuteReader();
        if(!reader.Read()) {reader.Close();ClearStructureEvents(s,id,profile.Algorithm);return;}
        Guid previousAcquisition=Guid.Parse(reader.GetString(0)),structure=Guid.Parse(reader.GetString(1));
        reader.Close();
        if(structure==profile.Id) { ClearStructureEvents(s,id,profile.Algorithm);return; }
        var before=Snapshot(s,structure);
        var contexts=Contexts(s,id,profile.Algorithm);
        foreach(string context in contexts.DefaultIfEmpty(""))
        {
            var revision=context.Length==0?null:Revision(s,Guid.Parse(context));
            var diff=SchemaDiff.Compare(before,profile,revision) with {
                PreviousAcquisition=previousAcquisition,CurrentAcquisition=Guid.Parse(id)};
            if(diff.Changes.Length>0) s.Exec("INSERT INTO ObservationChanges VALUES($p0,$p1,$p2,$p3)",
                id,profile.Algorithm,context,Pack(diff));
        }
        ProjectStructureEvents(s,before,profile,previousAcquisition,Guid.Parse(id),sequence);
    }

    // One chronological projection per transition. Additional mapping contexts can be requested explicitly.
    public IReadOnlyList<SchemaComparison> Changes(params Guid[] feeds)=>Use(s=>feeds.Distinct().SelectMany(feed=>
        s.Strings("""
            SELECT c.definition FROM StructureComparisons c JOIN StructureHistory h ON h.id=c.current WHERE h.feed=$p0 ORDER BY c.rowid
            """,feed.ToString()).Concat(s.Strings("""
            SELECT c.definition FROM ObservationChanges c JOIN FeedAcquisitions a ON a.id=c.acquisition
            WHERE a.feed=$p0 AND c.context=(SELECT min(c2.context) FROM ObservationChanges c2
                WHERE c2.acquisition=c.acquisition AND c2.algorithm=c.algorithm)
            ORDER BY a.sequence,c.algorithm
            """,feed.ToString())).Select(Decode<SchemaComparison>)).ToArray(),false);

    public IReadOnlyList<SchemaComparison> ChangesForRevision(Guid revision)=>Use(s=>s.Strings("""
        SELECT c.definition FROM ObservationChanges c JOIN FeedAcquisitions a ON a.id=c.acquisition
        WHERE c.context=$p0 ORDER BY a.sequence,c.algorithm
        """,revision.ToString()).Select(Decode<SchemaComparison>).ToArray(),false);

    private static void RestoreObservation(Session s,StructureObservation row)
    {
        var profile=Snapshot(s,row.StructureId);
        Policy.Check(row.AcquisitionId!=Guid.Empty && row.Sequence is >0 and <long.MaxValue &&
            row.FeedId==profile.FeedId && row.Hash==profile.Hash && row.Algorithm==profile.Algorithm &&
            row.Revisions.Length==row.Revisions.Distinct().Count());
        string id=row.AcquisitionId.ToString(),feed=row.FeedId.ToString(),at=row.AcquiredAt.ToString("O");
        s.Exec("INSERT INTO FeedAcquisitions VALUES($p0,$p1,$p2,$p3,$p4) ON CONFLICT(id) DO NOTHING",
            id,feed,row.Sequence,row.Hash,at);
        Policy.Check(s.One("SELECT 1 FROM FeedAcquisitions WHERE id=$p0 AND feed=$p1 AND sequence=$p2 AND hash=$p3 AND acquired=$p4",
            id,feed,row.Sequence,row.Hash,at)!=null);
        if(row.Revisions.Length==0) ObserveAcquisition(s,row.AcquisitionId,profile,null,row.ObservedAt);
        foreach(var revision in row.Revisions) ObserveAcquisition(s,row.AcquisitionId,profile,revision,row.ObservedAt);
    }

}
