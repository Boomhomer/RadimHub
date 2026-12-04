using System.Text;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed class FeedIndex(FeedCatalog catalog,WorkerClient worker)
{
    // Ordering alone can persuade SQLite to scan the entire generation for every unmatched hash.
    internal const string FindBodySql="""
        SELECT ordinal,bodyG,bodyOrdinal FROM Records INDEXED BY MembersByHash WHERE g=$p1 AND contentHash=$p2
        AND ordinal>coalesce((SELECT max(priorOrdinal) FROM Records WHERE g=$p0 AND contentHash=$p2),0)
        ORDER BY ordinal LIMIT 1
        """;

    public static long EstimateBytes(long inputBytes,IndexDefinition definition)=>
        checked((2L<<20)+inputBytes*(definition.Mode switch { IndexMode.Structural=>8,IndexMode.Full=>16,_=>10 })*
            (definition.Trigram?2:1));

    public async Task<GenerationReport> BuildAsync(Guid feed,IndexDefinition definition,IndexBudgets? budgets=null,
        CancellationToken cancellation=default,Guid? reuseGeneration=null)=>await Build(feed,definition,budgets,cancellation,reuseGeneration,null);

    internal async Task<GenerationReport> Build(Guid feed,IndexDefinition definition,IndexBudgets? budgets,CancellationToken cancellation,
        Guid? reuseGeneration,Guid? updateAttempt)
    {
        budgets??=new();
        budgets.Validate();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(budgets.Total);
        var ct=deadline.Token;
        ct.ThrowIfCancellationRequested();
        // SPB-07D.4.4.1: a suspended feed gets no new generation; the Ready transition checks again.
        if(catalog.IsFeedSuspended(feed)) throw new InvalidOperationException("RestoreSuspended");
        var acquisition=catalog.Load(feed).LastSuccess??throw new InvalidOperationException("NoSnapshot");
        var revision=definition.RevisionId is Guid id?catalog.LoadRevision(id):null;
        if ((definition.Mode==IndexMode.Semantic)!=(revision!=null) || revision!=null &&
            (revision.Confirmed==null || revision.FeedId!=feed || definition.RecordPath!=null && definition.RecordPath!=revision.Plan.RecordPath))
            throw new InvalidOperationException("ConfirmedMappingRequired");
        definition=Normalize(definition,revision);
        if(definition.KeyFields is {} keys && (keys.Length is <1 or >8 || keys.Distinct().Count()!=keys.Length ||
            keys.Any(k=>revision==null || !revision.Plan.Fields.Any(f=>f.FieldId==k && f.Parameters==null) ||
                definition.Fields!=null && !definition.Fields.Contains(k))))
            throw new ArgumentException("InvalidRecordKey");
        if (revision!=null) MappingRules.ValidateOverflowKeys(revision.Plan,catalog.ReadMappingKeys(revision.RevisionId));
        var request=new IndexRequest(acquisition.Hash,definition.Mode,definition.RecordPath,definition.Paths??[],revision?.Plan,
            budgets.OutputBytes,budgets.Frames,budgets.Records,budgets.Values,definition.Fields) {KeyFields=definition.KeyFields};
        request.Validate();
        if (acquisition.Bytes>budgets.InputBytes) throw new InvalidDataException("InputBudget");
        using var snapshot=await new FeedAcquirer(catalog,worker).OpenSnapshotAsync(acquisition.Hash,ct).ConfigureAwait(false);
        using var lease=catalog.IndexWriterLock();
        var meter=new DiskMeter(catalog.Root,budgets);
        catalog.RecoverIndexUnderLock(ct,meter.LimitTransaction);
        // An invalidated (protected) generation is never a reuse basis.
        long basis=catalog.Use(s=>reuseGeneration==null?0L:FeedCatalog.IsProtected(s,reuseGeneration.Value)?
            throw new InvalidOperationException("BaseChanged"):s.One("""
            SELECT g FROM FeedGenerations WHERE feed=$p0 AND id=$p1 AND state='Active' AND algorithm=2 AND definition=$p2
            """,feed.ToString(),reuseGeneration.ToString(),FeedCatalog.Pack(definition)) as long? ?? throw new InvalidOperationException("BaseChanged"),false);
        long usedBefore=catalog.Use(UsedPagesBytes,false);
        long estimate=catalog.Use(s=>s.One("""
            SELECT CAST(c.usedGrowth*(1.0*$p2/c.bytes) AS INTEGER) FROM GenerationCosts c JOIN FeedGenerations f ON f.g=c.g
            WHERE f.feed=$p0 AND f.definition=$p1 AND c.bytes>0 AND c.usedGrowth>0 AND (c.basis=0 OR $p3<>0) AND f.algorithm=2
            ORDER BY (c.basis<>0)=($p3<>0) DESC,f.g DESC LIMIT 1
            """,feed.ToString(),FeedCatalog.Pack(definition),acquisition.Bytes,basis) as long?,false)??EstimateBytes(acquisition.Bytes,definition);
        long reusable=catalog.Use(s=>checked((long)s.One("PRAGMA freelist_count")!*(long)s.One("PRAGMA page_size")!),false);
        // Estimates describe likely growth. The SQLite pager enforces actual capacity at each write.
        ct.ThrowIfCancellationRequested();
        var identity=new GenerationIdentity(feed,Guid.NewGuid(),acquisition.AcquisitionId,acquisition.Hash,revision?.RevisionId);
        string owner=Guid.NewGuid().ToString();
        long g=catalog.Use(s=>{
            meter.LimitTransaction(s);
            FeedCatalog.RequireActive(s,feed);
            if(basis!=0 && FeedCatalog.IsProtected(s,reuseGeneration!.Value))
                throw new InvalidOperationException("BaseChanged");
            s.Exec("""
                INSERT INTO FeedGenerations(id,feed,acquisition,hash,revision,mode,algorithm,budgets,definition,trigram,state,owner,created,updateAttempt)
                VALUES($p0,$p1,$p2,$p3,$p4,$p5,2,$p6,$p7,$p8,'Building',$p9,$p10,$p11)
                """,identity.GenerationId.ToString(),feed.ToString(),identity.AcquisitionId?.ToString(),identity.Hash,
                identity.RevisionId?.ToString(),definition.Mode.ToString(),FeedCatalog.Pack(budgets),FeedCatalog.Pack(definition),
                definition.Trigram,owner,DateTimeOffset.UtcNow.ToString("O"),updateAttempt?.ToString());
            return (long)s.One("SELECT last_insert_rowid()")!;
        });
        try
        {
            using var writer=new BatchWriter(catalog,g,revision,definition,meter,budgets.BatchRecords,basis);
            var result=await worker.IndexAsync(snapshot,request,budgets,writer.Consume,ct).ConfigureAwait(false);
            var end=result.Footer;
            var overflow=FeedCatalog.DescribeValueOverflow(revision?.Plan,end.Overflow);
            if (end.Hash!=identity.Hash || end.Bytes!=acquisition.Bytes || end.Nodes!=acquisition.Nodes || end.Paths!=acquisition.Paths)
                throw new InvalidDataException("SnapshotMismatch");
            var metrics=catalog.Use(s=>{
                meter.LimitTransaction(s);
                FeedCatalog.RequireActive(s,feed);
                if(basis!=0 && FeedCatalog.IsProtected(s,reuseGeneration!.Value))
                    throw new InvalidOperationException("BaseChanged");
                s.Exec("INSERT INTO GenerationOrigins SELECT DISTINCT g,bodyG FROM Records WHERE g=$p0",g);
                if (!Equals(s.One("SELECT count(*) FROM Records WHERE g=$p0",g),end.Records) ||
                    !writer.VerifyPostings(s,writer.WrittenValues) ||
                    !Equals(s.One("SELECT count(*) FROM Records r JOIN IndexedValues v ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal WHERE r.g=$p0",g),end.Values) ||
                    end.Overflow!=null && !FeedCatalog.VerifyValueOverflow(s,g,end.Overflow,ct) ||
                    !Equals(s.One("SELECT count(*) FROM StructurePaths WHERE g=$p0 AND stats IS NOT NULL",g),(long)end.Paths))
                    throw new InvalidDataException("IndexIntegrity");
                s.Exec("""
                    UPDATE FeedGenerations SET state='Ready',owner=NULL,completed=$p2,records=$p3,paths=$p4,vals=$p5,diagnostic=$p6
                    WHERE g=$p0 AND owner=$p1 AND state='Building'
                    """,g,owner,DateTimeOffset.UtcNow.ToString("O"),end.Records,end.Paths,end.Values,overflow==null?null:FeedCatalog.ValuesOmitted);
                if (!Equals(s.One("SELECT changes()"),1L)) throw new InvalidOperationException("GenerationOwner");
                FeedCatalog.StoreValueLengths(s,identity.Hash,result.ValueLengths);
                FeedCatalog.RecordValueOverflow(s,g,overflow);
                long growth=Math.Max(0,UsedPagesBytes(s)-usedBefore);
                var changes=writer.Changes(s);
                s.Exec("INSERT INTO GenerationCosts VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6)",g,end.Bytes,growth,writer.WrittenValues,basis,changes.DetectionMs,changes.WriteMs);
                meter.Check();
                ct.ThrowIfCancellationRequested();
                return (growth,changes);
            });
            return new(identity,end,result.WireBytes,result.Frames,estimate,meter.DbPeak,meter.WalPeak,writer.Batches)
                {ReusableBytes=reusable,Changes=metrics.changes,UsedGrowthBytes=metrics.growth,Overflow=overflow};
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
            try
            {
                bool failed=catalog.Use(s=>{
                    meter.LimitTransaction(s);
                    s.Exec("""
                        UPDATE FeedGenerations SET state=$p2,owner=NULL,completed=$p3,diagnostic=$p4
                        WHERE g=$p0 AND owner=$p1 AND state='Building'
                        """,g,owner,reason=="Canceled"?"Canceled":"Failed",DateTimeOffset.UtcNow.ToString("O"),reason);
                    bool changed=Equals(s.One("SELECT changes()"),1L);
                    if (changed && e is MappedValueOverflowException overflow && revision!=null)
                        FeedCatalog.RecordValueOverflow(s,g,[FeedCatalog.DescribeValueOverflow(revision.Plan,overflow.Failure)]);
                    return changed;
                });
                if (failed) catalog.ClearIndexRows(g,limitWrite:meter.LimitTransaction);
            }
            catch(Exception cleanup) {e.Data["CleanupFailure"]=cleanup is SqliteException sql?$"Sqlite{sql.SqliteErrorCode}":"CleanupPending";}
            throw;
        }
    }

    internal static IndexDefinition Normalize(IndexDefinition def,MappingRevision? revision)=>def with {
        RecordPath=revision?.Plan.RecordPath??def.RecordPath,Paths=def.Paths?.Distinct().Order(StringComparer.Ordinal).ToArray(),
        Fields=def.Fields?.Distinct().Order().ToArray(),KeyFields=def.KeyFields?.ToArray()};

    /// <summary>Logical keys use exactly one nonempty original value per component.</summary>
    public static string? FingerprintRecordKey(string[][] originalValues) =>
        originalValues.Length > 0 && originalValues.All(part => part.Length == 1 && part[0].Length > 0)
            ? Convert.ToHexString(SHA256.HashData(MappingWire.Encode(originalValues))) : null;

    private static long UsedPagesBytes(Session s)=>((long)s.One("PRAGMA page_count")!-(long)s.One("PRAGMA freelist_count")!)*(long)s.One("PRAGMA page_size")!;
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
        private readonly SqliteCommand record,value,fts,trigram,member,findBody,omission;
        private readonly long basis;
        private readonly Guid[] keys;
        private long reused,moved,detectionTicks,writeTicks;
        internal long WrittenValues {get;private set;}
        private readonly DiskMeter meter;
        private readonly bool useTrigram;
        private readonly Dictionary<string,int> paths=new(StringComparer.Ordinal);
        private readonly IReadOnlyDictionary<Guid,string> mappedPaths;
        private readonly Dictionary<Guid,MappingField> fields;
        private readonly IReadOnlyDictionary<Guid,string> parameterPaths;
        private readonly int batchRecords;
        private long ordinal,firstValue,lastValue;
        internal int Batches;
        internal BatchWriter(FeedCatalog catalog,long generation,MappingRevision? revision,IndexDefinition definition,DiskMeter meter,int batchRecords,long basis)
        {
            this.generation=generation;
            this.batchRecords=batchRecords;
            this.meter=meter;
            this.useTrigram=definition.Trigram;
            this.basis=basis;
            keys=definition.KeyFields??[];
            mappedPaths=revision==null?new Dictionary<Guid,string>():MappingRules.FieldPaths(revision.Plan);
            fields=revision?.Plan.Fields.ToDictionary(f=>f.FieldId)??[];
            parameterPaths=revision==null?new Dictionary<Guid,string>():MappingRules.ParameterPaths(revision.Plan);
            session=catalog.OpenIndexSession();
            session.Db.DefaultTimeout=1;
            session.Exec("PRAGMA temp_store=MEMORY; PRAGMA cache_size=-8192; PRAGMA cache_spill=OFF");
            SqliteCommand Prepare(string sql,int count)
            {
                var cmd=session.Command(sql,new object?[count]);
                cmd.Parameters[0].Value=generation;
                return cmd;
            }
            record=Prepare("INSERT INTO IndexBodies VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6)",7);
            member=Prepare("""
                INSERT INTO Records SELECT $p0,$p1,$p2,$p3,b.g,b.ordinal,CASE WHEN b.detail=$p6 THEN NULL ELSE $p6 END,$p7,$p8,$p9
                FROM IndexBodies b WHERE b.g=$p4 AND b.ordinal=$p5
                """,10);
            findBody=Prepare(FindBodySql,3);
            findBody.Parameters[1].Value=basis;
            value=Prepare("""
                INSERT INTO IndexedValues(g,ordinal,path,field,category,interpreted,text,folded,unit,parameter)
                VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8,$p9) RETURNING id
                """,10);
            fts=Prepare("INSERT INTO ValueFTS(rowid,text) VALUES($p0,$p1)",2);
            trigram=Prepare("INSERT INTO ValueTrigram(rowid,text) VALUES($p0,$p1)",2);
            omission=Prepare("INSERT INTO IndexOmittedValues VALUES($p0,$p1,$p2,$p3,$p4,$p5)",6);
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
            var tx=session.Begin();
            long started=Stopwatch.GetTimestamp();
            member.Transaction=findBody.Transaction=record.Transaction=value.Transaction=fts.Transaction=trigram.Transaction=tx;
            omission.Transaction=tx;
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
                session.Commit();
                Batches++;
                meter.Check();
            }
            finally {session.Abort();writeTicks+=Stopwatch.GetTimestamp()-started;}
        }
        private void Insert(ExtractedRecord row)
        {
            ordinal++;
            long started=Stopwatch.GetTimestamp();
            long origin=generation,bodyOrdinal=ordinal,prior=0;
            if(basis!=0)
            {
                findBody.Parameters[2].Value=row.ContentHash!;
                using var match=findBody.ExecuteReader();
                if(match.Read()) {prior=match.GetInt64(0);origin=match.GetInt64(1);bodyOrdinal=match.GetInt64(2);}
            }
            detectionTicks+=Stopwatch.GetTimestamp()-started;
            byte[] detail=MappingWire.Encode(row.Detail);
            string? key=keys.Length==0?null:FingerprintRecordKey(keys.Select(k=>row.Fields.First(f=>f.FieldId==k).Original).ToArray());
            if(prior==0)
            {
                record.Parameters[1].Value=ordinal;
                record.Parameters[2].Value=row.Path;
                record.Parameters[3].Value=row.Occurrence;
                record.Parameters[4].Value=detail;
                record.Parameters[5].Value=row.Limited;
                IndexedProductParameters? collection=null;
                if (row.Fields.SingleOrDefault(f=>f.Parameters!=null) is { } mappedCollection)
                {
                    var definitions=fields[mappedCollection.FieldId].Parameters!;
                    var parameters=mappedCollection.Parameters!;
                    collection=new(mappedCollection.FieldId,definitions.Select((p,i)=>
                        ProductParameterLimits.Describe(p,parameterPaths[p.Binding.FieldId],parameters[i])).ToArray());
                }
                string? parameterJson=collection==null?null:FeedCatalog.Pack(collection);
                if(parameterJson!=null && Encoding.UTF8.GetByteCount(parameterJson)>IndexedProductParameters.MaximumBytes)
                    throw new InvalidDataException("ProductParameterStorageBudget");
                record.Parameters[6].Value=(object?)parameterJson??DBNull.Value;
                record.ExecuteNonQuery();
                foreach (var mapped in row.Fields) InsertOmissions(mapped);
                foreach (var scalar in row.Values) AddValue(scalar.Path,null,false,scalar.Text);
                if(collection!=null)
                {
                    var field=fields[collection.Field];
                    foreach(var parameter in collection.Values.Where(p=>p.Original.Length>0))
                    {
                        int path=paths[parameter.Path];
                        AddValue(path,field,false,parameter.Name,parameter:true);
                        AddValue(path,field,true,parameter.Name,parameter:true);
                        foreach(string item in parameter.Original) AddValue(path,field,false,item,parameter:true);
                        foreach(string item in parameter.Interpreted) AddValue(path,field,true,item,parameter:true);
                    }
                }
                foreach (var mapped in row.Fields)
                {
                    if (mapped.Original.Length==0 && mapped.Interpreted.Length==0) continue;
                    int path=paths[mappedPaths[mapped.FieldId]];
                    var field=fields[mapped.FieldId];
                    var proofs=mapped.UnitValues?.Where(p=>p.ResultIndex!=null).ToDictionary(p=>p.ResultIndex!.Value);
                    for(int i=0;i<mapped.Original.Length;i++)
                        AddValue(path,field,false,mapped.Original[i],proofs!=null?new(i):null);
                    for(int i=0;i<mapped.Interpreted.Length;i++)
                    {
                        var proof=proofs?.GetValueOrDefault(i);
                        AddValue(path,field,true,mapped.Interpreted[i],proof==null?null:new(proof.OriginalIndex,proof));
                    }
                }
            }
            else {reused++;if(prior!=ordinal) moved++;}
            object?[] args=[ordinal,row.Path,row.Occurrence,origin,bodyOrdinal,detail,row.ContentHash,key,prior==0?null:prior];
            for(int i=0;i<args.Length;i++) member.Parameters[i+1].Value=args[i]??DBNull.Value;
            if(member.ExecuteNonQuery()!=1) throw new InvalidDataException("MissingIndexBody");
        }

        private void InsertOmissions(FieldValues field)
        {
            if (field.Parameters is { } parameters)
                foreach (var parameter in parameters) InsertOmissions(parameter);
            if (field.Omitted is not {Length:>0} omitted) return;
            omission.Parameters[1].Value=ordinal;
            omission.Parameters[2].Value=field.FieldId.ToString();
            foreach (var item in omitted)
            {
                omission.Parameters[3].Value=item.Ordinal;
                omission.Parameters[4].Value=(int)item.Stage;
                omission.Parameters[5].Value=item.Length;
                omission.ExecuteNonQuery();
            }
        }

        internal RecordChanges Changes(Session s)
        {
            long previous=basis==0?0:(long)s.One("SELECT records FROM FeedGenerations WHERE g=$p0",basis)!;
            long modified=basis==0 || keys.Length==0?0:(long)s.One("""
                SELECT count(*) FROM (SELECT recordKey FROM Records WHERE g=$p0 AND recordKey IS NOT NULL
                    GROUP BY recordKey HAVING count(*)=1 AND max(priorOrdinal) IS NULL) n
                JOIN (SELECT recordKey FROM Records WHERE g=$p1 AND recordKey IS NOT NULL GROUP BY recordKey HAVING count(*)=1) old
                USING(recordKey)
                """,generation,basis)!;
            return new(reused,modified,ordinal-reused-modified,previous-reused-modified,moved,WrittenValues,
                detectionTicks*1000.0/Stopwatch.Frequency,(writeTicks-detectionTicks)*1000.0/Stopwatch.Frequency);
        }
        private void AddValue(int path,MappingField? field,bool interpreted,string text,SearchUnitLink? unit=null,bool parameter=false)
        {
            WrittenValues++;
            string folded=Fold(text);
            value.Parameters[1].Value=ordinal;
            value.Parameters[2].Value=path;
            value.Parameters[3].Value=(object?)field?.FieldId.ToString()??DBNull.Value;
            value.Parameters[4].Value=(object?)field?.Category??DBNull.Value;
            value.Parameters[5].Value=interpreted;
            value.Parameters[6].Value=text;
            value.Parameters[7].Value=folded;
            value.Parameters[8].Value=unit==null?DBNull.Value:Encoding.UTF8.GetString(MappingWire.Encode(unit));
            value.Parameters[9].Value=parameter;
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
            member.Dispose();findBody.Dispose();record.Dispose();
            value.Dispose();
            fts.Dispose();
            trigram.Dispose();
            omission.Dispose();
            session.Dispose();
        }
    }
}
