using System.Text;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed class FeedIndex(FeedCatalog catalog,WorkerClient worker)
{
    public static long EstimateBytes(long inputBytes,IndexDefinition definition)=>
        checked((2L<<20)+inputBytes*(definition.Mode switch { IndexMode.Structural=>8,IndexMode.Full=>16,_=>10 })*
            (definition.Trigram?2:1));

    public async Task<GenerationReport> BuildAsync(Guid feed,IndexDefinition definition,IndexBudgets? budgets=null,
        CancellationToken cancellation=default)
    {
        budgets??=new();
        budgets.Validate();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(budgets.Total);
        var ct=deadline.Token;
        ct.ThrowIfCancellationRequested();
        var acquisition=catalog.Load(feed).LastSuccess??throw new InvalidOperationException("NoSnapshot");
        var revision=definition.RevisionId is Guid id?catalog.LoadRevision(id):null;
        if ((definition.Mode==IndexMode.Semantic)!=(revision!=null) || revision!=null &&
            (revision.Confirmed==null || revision.FeedId!=feed || definition.RecordPath!=null && definition.RecordPath!=revision.Plan.RecordPath))
            throw new InvalidOperationException("ConfirmedMappingRequired");
        definition=definition with {Paths=definition.Paths?.ToArray(),Fields=definition.Fields?.ToArray(),RecordPath=revision?.Plan.RecordPath??definition.RecordPath};
        var request=new IndexRequest(acquisition.Hash,definition.Mode,definition.RecordPath,definition.Paths??[],revision?.Plan,
            budgets.OutputBytes,budgets.Frames,budgets.Records,budgets.Values,definition.Fields);
        request.Validate();
        if (acquisition.Bytes>budgets.InputBytes) throw new InvalidDataException("InputBudget");
        using var snapshot=await new FeedAcquirer(catalog,worker).OpenSnapshotAsync(acquisition.Hash,ct).ConfigureAwait(false);
        using var lease=catalog.IndexWriterLock();
        var meter=new DiskMeter(catalog.Root,budgets);
        catalog.RecoverIndexUnderLock(ct,meter.LimitTransaction);
        long estimate=EstimateBytes(acquisition.Bytes,definition);
        long reusable=catalog.Use(s=>checked((long)s.One("PRAGMA freelist_count")!*(long)s.One("PRAGMA page_size")!),false);
        // Estimates describe likely growth. The SQLite pager enforces actual capacity at each write.
        ct.ThrowIfCancellationRequested();
        var identity=new GenerationIdentity(feed,Guid.NewGuid(),acquisition.AcquisitionId,acquisition.Hash,revision?.RevisionId);
        string owner=Guid.NewGuid().ToString();
        long g=catalog.Use(s=>{
            meter.LimitTransaction(s);
            s.Exec("""
                INSERT INTO FeedGenerations(id,feed,acquisition,hash,revision,mode,algorithm,budgets,definition,trigram,state,owner,created)
                VALUES($p0,$p1,$p2,$p3,$p4,$p5,1,$p6,$p7,$p8,'Building',$p9,$p10)
                """,identity.GenerationId.ToString(),feed.ToString(),identity.AcquisitionId?.ToString(),identity.Hash,
                identity.RevisionId?.ToString(),definition.Mode.ToString(),FeedCatalog.Pack(budgets),FeedCatalog.Pack(definition),
                definition.Trigram,owner,DateTimeOffset.UtcNow.ToString("O"));
            return (long)s.One("SELECT last_insert_rowid()")!;
        });
        try
        {
            using var writer=new BatchWriter(catalog,g,revision,definition.Trigram,meter,budgets.BatchRecords);
            var result=await worker.IndexAsync(snapshot,request,budgets,writer.Consume,ct).ConfigureAwait(false);
            var end=result.Footer;
            if (end.Hash!=identity.Hash || end.Bytes!=acquisition.Bytes || end.Nodes!=acquisition.Nodes || end.Paths!=acquisition.Paths)
                throw new InvalidDataException("SnapshotMismatch");
            catalog.Use(s=>{
                meter.LimitTransaction(s);
                if (!Equals(s.One("SELECT count(*) FROM Records WHERE g=$p0",g),end.Records) ||
                    !writer.VerifyPostings(s,end.Values) ||
                    !Equals(s.One("SELECT count(*) FROM IndexedValues WHERE g=$p0",g),end.Values) ||
                    !Equals(s.One("SELECT count(*) FROM StructurePaths WHERE g=$p0 AND stats IS NOT NULL",g),(long)end.Paths))
                    throw new InvalidDataException("IndexIntegrity");
                s.Exec("""
                    UPDATE FeedGenerations SET state='Ready',owner=NULL,completed=$p2,records=$p3,paths=$p4,vals=$p5
                    WHERE g=$p0 AND owner=$p1 AND state='Building'
                    """,g,owner,DateTimeOffset.UtcNow.ToString("O"),end.Records,end.Paths,end.Values);
                if (!Equals(s.One("SELECT changes()"),1L)) throw new InvalidOperationException("GenerationOwner");
                meter.Check();
                ct.ThrowIfCancellationRequested();
                return true;
            });
            return new(identity,end,result.WireBytes,result.Frames,estimate,meter.DbPeak,meter.WalPeak,writer.Batches){ReusableBytes=reusable};
        }
        catch(Exception e)
        {
            string reason=e switch {
                SqliteException {SqliteErrorCode:13}=>"SqliteFull",
                XmlProcessingException xml=>xml.Code,
                OperationCanceledException when cancellation.IsCancellationRequested=>"Canceled",
                OperationCanceledException or TimeoutException=>"Timeout",
                InvalidDataException {Message:"DiskBudget"}=>"DiskBudget",
                _=>"IndexFailed"};
            bool failed=catalog.Use(s=>{
                meter.LimitTransaction(s);
                s.Exec("""
                    UPDATE FeedGenerations SET state=$p2,owner=NULL,completed=$p3,diagnostic=$p4
                    WHERE g=$p0 AND owner=$p1 AND state='Building'
                    """,g,owner,reason=="Canceled"?"Canceled":"Failed",DateTimeOffset.UtcNow.ToString("O"),reason);
                return Equals(s.One("SELECT changes()"),1L);
            });
            if (failed) catalog.ClearIndexRows(g,limitWrite:meter.LimitTransaction);
            throw;
        }
    }

    internal static string Fold(string text)=>text.Normalize(NormalizationForm.FormC).ToUpperInvariant();

    private sealed class DiskMeter(string root,IndexBudgets budgets)
    {
        private readonly string directory=Path.Combine(root,"library");
        private readonly DriveInfo drive=new(Path.GetPathRoot(root)!);
        internal long DbPeak,WalPeak;
        internal long Check()
        {
            long db=0,wal=0,total=0;
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
            {
                total=checked(total+file.Length);
                if (file.Name=="feed.db") db=file.Length;
                if (file.Name=="feed.db-wal") wal=file.Length;
            }
            DbPeak=Math.Max(DbPeak,db);
            WalPeak=Math.Max(WalPeak,wal);
            long free=drive.AvailableFreeSpace-budgets.FreeReserve;
            if (db>budgets.DatabaseBytes || total>budgets.DiskBytes || free<0)
                throw new InvalidDataException("DiskBudget");
            // With spilling disabled, a transaction appends at most one WAL frame per dirty page.
            // Budget both the complete database and a second copy of every page in the WAL.
            return Math.Min(budgets.DiskBytes-(total-db),free+db);
        }
        internal void LimitTransaction(Session s)
        {
            long capacity=Check();
            long size=(long)s.One("PRAGMA page_size")!;
            long pages=Math.Min(budgets.DatabaseBytes/size,Math.Max(0,capacity-32-32768)/(2*size+24+32));
            s.Exec("PRAGMA cache_spill=OFF");
            if (pages<1 || (long)s.One(FormattableString.Invariant($"PRAGMA max_page_count={pages}"))!>pages)
                throw new InvalidDataException("DiskBudget");
        }
    }

    private sealed class BatchWriter : IDisposable
    {
        private readonly Session session;
        private readonly long generation;
        private readonly SqliteCommand record,value,fts,trigram;
        private readonly DiskMeter meter;
        private readonly bool useTrigram;
        private readonly Dictionary<string,int> paths=new(StringComparer.Ordinal);
        private readonly IReadOnlyDictionary<Guid,string> mappedPaths;
        private readonly Dictionary<Guid,MappingField> fields;
        private readonly int batchRecords;
        private long ordinal,firstValue,lastValue;
        internal int Batches;
        internal BatchWriter(FeedCatalog catalog,long generation,MappingRevision? revision,bool useTrigram,DiskMeter meter,int batchRecords)
        {
            this.generation=generation;
            this.batchRecords=batchRecords;
            this.meter=meter;
            this.useTrigram=useTrigram;
            mappedPaths=revision==null?new Dictionary<Guid,string>():MappingRules.FieldPaths(revision.Plan);
            fields=revision?.Plan.Fields.ToDictionary(f=>f.FieldId)??[];
            session=catalog.OpenIndexSession();
            session.Db.DefaultTimeout=1;
            session.Exec("PRAGMA temp_store=MEMORY; PRAGMA cache_size=-8192; PRAGMA cache_spill=OFF");
            SqliteCommand Prepare(string sql,int count)
            {
                var cmd=session.Command(sql,new object?[count]);
                cmd.Parameters[0].Value=generation;
                return cmd;
            }
            record=Prepare("INSERT INTO Records VALUES($p0,$p1,$p2,$p3,$p4,$p5)",6);
            value=Prepare("""
                INSERT INTO IndexedValues(g,ordinal,path,field,category,interpreted,text,folded)
                VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7) RETURNING id
                """,8);
            fts=Prepare("INSERT INTO ValueFTS(rowid,text) VALUES($p0,$p1)",2);
            trigram=Prepare("INSERT INTO ValueTrigram(rowid,text) VALUES($p0,$p1)",2);
        }
        internal async Task Consume(ChannelReader<IndexPacket> queue,CancellationToken ct)
        {
            var packets=new List<IndexPacket>(batchRecords);
            int bytes=0;
            await foreach(var packet in queue.ReadAllAsync(ct).ConfigureAwait(false))
            {
                packets.Add(packet);
                bytes+=packet.Size;
                if (packets.Count>=batchRecords || bytes>=2<<20)
                {
                    Write(packets,ct);
                    packets.Clear();
                    bytes=0;
                }
            }
            if (packets.Count>0) Write(packets,ct);
        }
        private void Write(List<IndexPacket> packets,CancellationToken ct)
        {
            using var tx=session.Db.BeginTransaction();
            session.Tx=tx;
            record.Transaction=value.Transaction=fts.Transaction=trigram.Transaction=tx;
            try
            {
                meter.LimitTransaction(session);
                foreach (var packet in packets)
                {
                    ct.ThrowIfCancellationRequested();
                    if (packet.Path is {} path)
                    {
                        paths.Add(path.Path.Canonical,path.Id);
                        session.Exec("INSERT INTO StructurePaths(g,path,canonical) VALUES($p0,$p1,$p2)",generation,path.Id,path.Path.Canonical);
                    }
                    else if (packet.Statistics is {} stats)
                        session.Exec("UPDATE StructurePaths SET stats=$p2 WHERE g=$p0 AND path=$p1",generation,
                            paths[stats.Path.Canonical],FeedCatalog.Pack(stats));
                    else Insert(packet.Record!);
                }
                meter.Check();
                tx.Commit();
                Batches++;
                meter.Check();
            }
            finally {session.Tx=null;}
        }
        private void Insert(ExtractedRecord row)
        {
            record.Parameters[1].Value=++ordinal;
            record.Parameters[2].Value=row.Path;
            record.Parameters[3].Value=row.Occurrence;
            record.Parameters[4].Value=MappingWire.Encode(row.Detail);
            record.Parameters[5].Value=row.Limited;
            record.ExecuteNonQuery();
            foreach (var scalar in row.Values) AddValue(scalar.Path,null,false,scalar.Text);
            foreach (var mapped in row.Fields)
            {
                if (mapped.Original.Length==0 && mapped.Interpreted.Length==0) continue;
                int path=paths[mappedPaths[mapped.FieldId]];
                var field=fields[mapped.FieldId];
                foreach (string text in mapped.Original) AddValue(path,field,false,text);
                foreach (string text in mapped.Interpreted) AddValue(path,field,true,text);
            }
        }
        private void AddValue(int path,MappingField? field,bool interpreted,string text)
        {
            string folded=Fold(text);
            value.Parameters[1].Value=ordinal;
            value.Parameters[2].Value=path;
            value.Parameters[3].Value=(object?)field?.FieldId.ToString()??DBNull.Value;
            value.Parameters[4].Value=(object?)field?.Category??DBNull.Value;
            value.Parameters[5].Value=interpreted;
            value.Parameters[6].Value=text;
            value.Parameters[7].Value=folded;
            long id=(long)value.ExecuteScalar()!;
            if (firstValue==0) firstValue=id;
            lastValue=id;
            fts.Parameters[0].Value=id;
            fts.Parameters[1].Value=folded;
            fts.ExecuteNonQuery();
            if (useTrigram)
            {
                trigram.Parameters[0].Value=id;
                trigram.Parameters[1].Value=folded;
                trigram.ExecuteNonQuery();
            }
        }
        internal bool VerifyPostings(Session s,long count)
        {
            // One exclusive index writer owns this contiguous rowid interval. Each value and its postings commit together.
            return Equals(s.One("SELECT count(*) FROM ValueFTS WHERE rowid BETWEEN $p0 AND $p1",firstValue,lastValue),count) &&
                (!useTrigram || Equals(s.One("SELECT count(*) FROM ValueTrigram WHERE rowid BETWEEN $p0 AND $p1",firstValue,lastValue),count));
        }
        public void Dispose()
        {
            record.Dispose();
            value.Dispose();
            fts.Dispose();
            trigram.Dispose();
            session.Dispose();
        }
    }
}
