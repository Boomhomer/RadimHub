using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    public HistorySession CompareHistory(HistoryRequest request,IProgress<ComparisonStage>? progress=null,
        CancellationToken cancellation=default) => HistorySession.Run(this,request,progress,cancellation,new());
}

public sealed partial class HistorySession : IAsyncDisposable
{
    private static readonly TimeSpan Lease=TimeSpan.FromMinutes(3);
    private readonly AnalyticalPins pins;
    private readonly AnalyticalStore temporary;
    private Session store=>temporary.Session;
    private readonly SemaphoreSlim gate=new(1);
    private readonly CancellationTokenSource closing=new();
    private readonly object disposeGate=new();
    private Task? disposal;
    private readonly IReadOnlyDictionary<Guid,SemanticField> schema;
    private HistoricalValues.Pair? valuePair;
    internal HistoryRequest Request {get;}
    public IReadOnlyList<HistorySource> Sources {get;private set;}=[];
    public HistorySummary Summary {get;private set;}=new(0,0,0,0,0,0,0,0,0,0,0,null,null,HistoryIdentityCompatibility.Unknown,false,null,null);
    public long TemporaryBytes {get;private set;}
    public bool LeaseExpired=>pins.Expired;

    private HistorySession(IndexSearch search,AnalyticalStore temporary,HistoryRequest request,IReadOnlyDictionary<Guid,SemanticField> schema)
    {
        pins=new(search,Lease,TimeSpan.FromSeconds(25));
        this.temporary=temporary;
        Request=request;
        this.schema=schema;
    }

    internal static HistorySession Run(FeedCatalog catalog,HistoryRequest request,IProgress<ComparisonStage>? progress,
        CancellationToken cancellation,HistoryBudget budget)
    {
        progress?.Report(ComparisonStage.Scope);
        var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Id);
        var keys=request.Identity.Fields.ToArray();
        if(request.Before==request.After || keys.Length is <1 or >ComparisonSession.IdentityLimit ||
            keys.Distinct().Count()!=keys.Length || keys.Any(id=>schema.GetValueOrDefault(id)?.Type!=RadimHub.XmlProcessing.Interpretation.Text))
            throw new ArgumentException("HistoryIdentity");
        request=request with {Identity=request.Identity with {Fields=keys},
            Values=request.Values==null?null:HistoricalValues.Validate(request.Values,schema)};
        var title=schema.Values.FirstOrDefault(f=>!f.Archived && f.Key=="name")?.Id;
        var valueFields=HistoricalValues.Projection(request.Values).ToHashSet();
        var fields=keys.Concat(new[]{title}.OfType<Guid>()).Concat(valueFields).Distinct().ToArray();
        var (search,generations)=catalog.PinHistory([(request.Feed,request.Before),(request.Feed,request.After)],request.IncludeCandidates,Lease,cancellation);
        AnalyticalStore? temporary=null;
        HistorySession? history=null;
        try
        {
            temporary=AnalyticalStore.Open(catalog.Root);
            history=new(search,temporary,request,schema);
            history.Materialize(generations.Select(g=>
            {
                var origin=search.Origin(g.Index.Identity,cancellation);
                var coverage=new ReadOnlyDictionary<Guid,QualityFieldCoverage>(fields.ToDictionary(id=>id,
                    id=>AnalyticalFields.Coverage(origin,schema[id],schema)));
                return new HistorySource(g,origin,coverage,origin.Definition.RecordPath!=null)
                    {IdentityFieldsCovered=keys.All(id=>coverage[id]==QualityFieldCoverage.Indexed)};
            }).ToArray(),fields,valueFields,title,budget,progress,cancellation);
            return history;
        }
        catch(Exception error)
        {
            try
            {
                if(history!=null) history.DisposeAsync().AsTask().GetAwaiter().GetResult();
                else {try {search.Dispose();} finally {temporary?.Dispose();}}
            }
            catch(Exception cleanup) {error.Data["AnalyticalCleanup"]=cleanup.GetType().Name;}
            throw;
        }
    }

    private void Materialize(HistorySource[] sources,Guid[] fields,HashSet<Guid> valueFields,Guid? title,HistoryBudget budget,IProgress<ComparisonStage>? progress,
        CancellationToken cancellation)
    {
        var first=sources[0];
        var second=sources[1];
        var compatibility=HistoryIdentityRules.Compatibility(first.Origin,second.Origin,first.Fields,second.Fields,Request.Identity.Fields);
        bool sameSource=first.Generation.Index.Identity.Hash==second.Generation.Index.Identity.Hash;
        store.Exec("""
            CREATE TABLE members(id INTEGER PRIMARY KEY,side INTEGER NOT NULL,k TEXT,ordinal INTEGER NOT NULL,occurrence INTEGER NOT NULL,
                data TEXT NOT NULL,status INTEGER NOT NULL,repeated INTEGER NOT NULL,name TEXT,valuesJson TEXT);
            CREATE INDEX historical_members ON members(k,side,id);
            CREATE TABLE pairs(k TEXT PRIMARY KEY,label TEXT NOT NULL,name TEXT,ns INTEGER,before INTEGER NOT NULL,after INTEGER NOT NULL,
                state INTEGER NOT NULL,changes INTEGER NOT NULL,uncertain INTEGER NOT NULL) WITHOUT ROWID;
            """);
        using var active=CancellationTokenSource.CreateLinkedTokenSource(cancellation,pins.Expiration);
        using var input=CancellationTokenSource.CreateLinkedTokenSource(active.Token);
        input.CancelAfter(budget.Duration??TimeSpan.FromMinutes(2));
        var token=input.Token;
        string packed=FeedCatalog.Pack(fields);
        long total=0,bytes=0;
        string? inputLimit=null,resultLimit=null;
        progress?.Report(ComparisonStage.Identities);
        for(int side=0;side<sources.Length && inputLimit==null;side++)
        {
            var source=sources[side];
            if(!source.Searchable) continue;
            long ordinal=0,scanned=0,missing=0,ambiguous=0,limited=0,repeated=0;
            bool exhausted=false;
            while(inputLimit==null)
            {
                var checkpoint=(total,bytes,scanned,missing,ambiguous,limited,repeated);
                Interrupt(token,ComparisonStage.Identities);
                try
                {
                    int read=temporary.Chunk(token,()=>
                    {
                        using var write=store.Command("INSERT INTO members(side,k,ordinal,occurrence,data,status,repeated,name,valuesJson) VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8)",
                            side,null,0,0,"",0,false,null,null);
                        write.Prepare();
                        return pins.Search.ReadComparison(source.Origin.Identity,source.Origin.Definition.RecordPath!,packed,ordinal,budget.Batch,
                            row=>Add(row,write),token);
                    });
                    if(read<budget.Batch && inputLimit==null) {exhausted=true;break;}
                }
                catch(Exception error) when(ComparisonSession.Limit(error,token,active.Token) is not null)
                {
                    (total,bytes,scanned,missing,ambiguous,limited,repeated)=checkpoint;
                    inputLimit=ComparisonSession.Limit(error,token,active.Token);
                }
                catch(Exception) when(active.IsCancellationRequested) {RequireActive(cancellation);throw;}
                finally {temporary.ClearInterrupt();}
            }
            sources[side]=source with {Exhausted=exhausted,Scanned=scanned,Missing=missing,Ambiguous=ambiguous,Limited=limited,Repeated=repeated};

            void Add(ComparisonInput row,SqliteCommand write)
            {
                token.ThrowIfCancellationRequested();
                if(inputLimit!=null) return;
                if(total>=budget.Records) {inputLimit="Records";return;}
                var (parts,status,isRepeated)=HistoryIdentityRules.Read(row,Request.Identity,source.Fields);
                string? key=parts==null?null:FeedCatalog.Pack(parts.Select(p=>p.Value));
                var original=Request.Identity.Fields.SelectMany(id=>row.Values.GetValueOrDefault(id)?.Original??[]).ToArray();
                string data=FeedCatalog.Pack(new MemberData(parts??[],original));
                string? values=key!=null && valueFields.Count>0?FeedCatalog.Pack(new HistoryValueMember(row.Ordinal,row.Occurrence,
                    row.Values.Where(v=>valueFields.Contains(v.Key)).ToDictionary())):null;
                string? name=title is Guid id && source.Fields[id]==QualityFieldCoverage.Indexed &&
                    row.Values.GetValueOrDefault(id) is {InterpretedLimited:false,Interpreted:[var value]}?value:null;
                long size=Encoding.UTF8.GetByteCount(data)+2L*Encoding.UTF8.GetByteCount(key??"")+Encoding.UTF8.GetByteCount(name??"")+
                    Encoding.UTF8.GetByteCount(values??"")+256;
                if(bytes+size>budget.PayloadBytes) {inputLimit="Storage";return;}
                write.Parameters[1].Value=(object?)key??DBNull.Value;
                write.Parameters[2].Value=row.Ordinal;
                write.Parameters[3].Value=row.Occurrence;
                write.Parameters[4].Value=data;
                write.Parameters[5].Value=(int)status;
                write.Parameters[6].Value=isRepeated;
                write.Parameters[7].Value=(object?)name??DBNull.Value;
                write.Parameters[8].Value=(object?)values??DBNull.Value;
                write.ExecuteNonQuery();
                bytes+=size;
                ordinal=row.Ordinal;
                total++;scanned++;
                if(status is HistoryKeyStatus.Missing or HistoryKeyStatus.Uncovered) missing++;
                if(status==HistoryKeyStatus.Ambiguous) ambiguous++;
                if(status==HistoryKeyStatus.Limited) limited++;
                if(isRepeated) repeated++;
            }
        }
        RequireActive(cancellation);
        Sources=Array.AsReadOnly(sources);
        if(Request.Values is {} options) valuePair=new(sources,schema,options);
        var counts=new long[5];
        long before=0,after=0,identities=0;
        bool matching=compatibility==HistoryIdentityCompatibility.Compatible ||
            compatibility==HistoryIdentityCompatibility.Conditional && Request.Identity.AllowConditional;
        progress?.Report(ComparisonStage.Values);
        using var result=CancellationTokenSource.CreateLinkedTokenSource(active.Token);
        result.CancelAfter(budget.ResultDuration??TimeSpan.FromSeconds(30));
        string cursor="";
        while(resultLimit==null)
        {
            Interrupt(result.Token,ComparisonStage.Values);
            try
            {
                var groups=ReadGroupBatch(cursor,result.Token);
                if(groups.Count==0) break;
                var rows=groups.Select(g=>(Group:g,State:Classify(g.Before,g.After))).ToArray();
                temporary.Chunk(result.Token,()=>
                {
                    using var write=store.Command("INSERT INTO pairs VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8)","","",null,null,0L,0L,0,0,0);
                    write.Prepare();
                    foreach(var (g,state) in rows)
                    {
                        result.Token.ThrowIfCancellationRequested();
                        string? name=g.After==1?g.AfterName:null;
                        int? ns=name==null?null:1;
                        if(name==null && g.Before==1) {name=g.BeforeName;if(name!=null) ns=0;}
                        write.Parameters[0].Value=g.Key;
                        write.Parameters[1].Value=HistoryIdentityRules.Format(Decode<string[]>(g.Key));
                        write.Parameters[2].Value=(object?)name??DBNull.Value;
                        write.Parameters[3].Value=(object?)ns??DBNull.Value;
                        write.Parameters[4].Value=g.Before;
                        write.Parameters[5].Value=g.After;
                        write.Parameters[6].Value=(int)state;
                        var changes=ScoreValues(g,state,compatibility==HistoryIdentityCompatibility.Conditional && Request.Identity.AllowConditional);
                        write.Parameters[7].Value=changes.Count(x=>x.Changed);
                        write.Parameters[8].Value=changes.Count(x=>x.Uncertain);
                        write.ExecuteNonQuery();
                    }
                    return true;
                });
                foreach(var (g,state) in rows)
                {
                    counts[(int)state]++;
                    if(g.Before>0) before++;
                    if(g.After>0) after++;
                    identities++;
                }
                cursor=groups[^1].Key;
                if(rows.Length<64) break;
            }
            catch(Exception error) when(ComparisonSession.Limit(error,result.Token,active.Token) is not null)
            {resultLimit=ComparisonSession.Limit(error,result.Token,active.Token);}
            catch(Exception) when(active.IsCancellationRequested) {RequireActive(cancellation);throw;}
            finally {temporary.ClearInterrupt();}
        }
        RequireActive(cancellation);
        bool complete=sources.All(s=>s.Complete) && inputLimit==null && resultLimit==null;
        long? net=complete && compatibility==HistoryIdentityCompatibility.Compatible && counts[3]==0 && counts[4]==0?counts[0]-counts[1]:null;
        Summary=new(sources[0].Scanned,sources[1].Scanned,before,after,identities,counts[0],counts[1],counts[2],counts[3],counts[4],
            sources.Sum(s=>s.Missing+s.Ambiguous+s.Limited),net,before==0 || net==null?null:100m*net.Value/before,compatibility,sameSource,inputLimit,resultLimit)
        {
            Evidence=new(inputLimit==null && resultLimit==null,sources.All(s=>s.Searchable && s.Exhausted),
                sources.All(s=>s.Generation.Available),sources.All(s=>s.Complete),
                compatibility==HistoryIdentityCompatibility.Compatible,resultLimit==null)
        };
        TemporaryBytes=temporary.Bytes;
        progress?.Report(Summary.LowerBound?ComparisonStage.Partial:ComparisonStage.Complete);

        void Interrupt(CancellationToken ct,ComparisonStage stage)=>
            temporary.Interrupt(ct,budget.SqlStep==null?null:()=>budget.SqlStep(stage));

        HistoryComparisonState Classify(long a,long b)
        {
            if(a>1 || b>1) return HistoryComparisonState.Ambiguous;
            if(!matching) return HistoryComparisonState.Unverified;
            if(a==1 && b==1) return sources.All(s=>s.Complete)?HistoryComparisonState.Retained:HistoryComparisonState.Unverified;
            if(sameSource || compatibility!=HistoryIdentityCompatibility.Compatible) return HistoryComparisonState.Unverified;
            if(b==1 && sources.All(s=>s.Complete)) return HistoryComparisonState.Added;
            if(a==1 && sources.All(s=>s.Complete)) return HistoryComparisonState.Removed;
            return HistoryComparisonState.Unverified;
        }
    }

    private List<Group> ReadGroupBatch(string cursor,CancellationToken token,bool one=false)
    {
        using var command=store.Command("""
            WITH keys AS MATERIALIZED (
                SELECT DISTINCT k FROM members WHERE k
            """+(one?"=$p0":">$p0")+"""
                 ORDER BY k LIMIT 64
            ), grouped AS MATERIALIZED (
                SELECT m.k,sum(m.side=0) AS b,sum(m.side=1) AS a,
                    max(CASE m.side WHEN 0 THEN m.name END) bn,max(CASE m.side WHEN 1 THEN m.name END) an,
                    min(CASE m.side WHEN 0 THEN m.id END) bi,min(CASE m.side WHEN 1 THEN m.id END) ai
                FROM keys JOIN members m ON m.k=keys.k GROUP BY m.k
            )
            SELECT grouped.k,b,a,bn,an,prior.valuesJson,later.valuesJson FROM grouped
            LEFT JOIN members prior ON b=1 AND prior.id=bi
            LEFT JOIN members later ON a=1 AND later.id=ai ORDER BY grouped.k
            """,cursor);
        using var reader=command.ExecuteReader();
        var result=new List<Group>(64);
        while(reader.Read())
        {
            token.ThrowIfCancellationRequested();
            result.Add(new(reader.GetString(0),reader.GetInt64(1),reader.GetInt64(2),
                reader[3] as string,reader[4] as string,reader[5] as string,reader[6] as string));
        }
        return result;
    }

    private sealed record Group(string Key,long Before,long After,string? BeforeName,string? AfterName,string? BeforeValues,string? AfterValues);
    private sealed record MemberData(ComparisonKeyPart[] Key,string[] Original);

    private HistoryValueChange[] ScoreValues(Group group,HistoryComparisonState state,bool conditional)=>
        valuePair?.Score([group.Before,group.After],[Parse(group.BeforeValues),Parse(group.AfterValues)],state,conditional)??[];

    private static HistoryValueMember? Parse(string? data)=>data==null?null:Decode<HistoryValueMember>(data);

    public IReadOnlyList<HistoryValueChange> ReadChanges(string identity,CancellationToken cancellation=default)=>Read(cancellation,()=>
    {
        object? state=store.One("SELECT state FROM pairs WHERE k=$p0",identity);
        if(state is not long kind) return [];
        var group=ReadGroupBatch(identity,cancellation,true).Single();
        return ScoreValues(group,(HistoryComparisonState)kind,Summary.Compatibility==HistoryIdentityCompatibility.Conditional && Request.Identity.AllowConditional);
    });

    public HistoryPage<HistoryRow> ReadPage(HistoryFilter filter,string? cursor=null,int size=48,CancellationToken cancellation=default) => Read(cancellation,()=>
    {
        ValidatePage(size);
        using var command=store.Command("""
            SELECT k,label,name,ns,before,after,state,changes,uncertain FROM pairs WHERE k>$p0
                AND ($p1 IS NULL OR state=$p1) AND ($p2 IS NULL OR k=$p2 OR instr(label,$p2)>0)
                AND (NOT $p4 OR changes>0) AND (NOT $p5 OR uncertain>0)
            ORDER BY k LIMIT $p3
            """,cursor??"",filter.State is {} state?(int?)state:null,string.IsNullOrEmpty(filter.Identity)?null:filter.Identity,size+1,filter.ChangesOnly,filter.UncertainOnly);
        using var reader=command.ExecuteReader();
        var rows=new List<HistoryRow>(size);
        while(reader.Read())
        {
            if(rows.Count==size) return new HistoryPage<HistoryRow>(rows,rows[^1].Cursor);
            var certainty=(HistoryComparisonState)reader.GetInt32(6);
            rows.Add(new(reader.GetString(0),reader.GetString(1),reader[2] as string,
                reader.IsDBNull(3)?null:Sources[reader.GetInt32(3)].Generation.Id,reader.GetInt64(4),reader.GetInt64(5),certainty,
                Summary.Compatibility==HistoryIdentityCompatibility.Conditional && Request.Identity.AllowConditional,
                Sources.All(s=>s.Complete) && certainty!=HistoryComparisonState.Unverified,reader.GetInt32(7),reader.GetInt32(8)));
        }
        return new HistoryPage<HistoryRow>(rows,null);
    });

    public HistoryPage<HistoryMember> ReadMembers(string? identity,long cursor=0,int size=48,CancellationToken cancellation=default) => Read(cancellation,()=>
    {
        ValidatePage(size);
        using var command=store.Command("""
            SELECT id,side,ordinal,occurrence,data,status,repeated FROM members
            WHERE k IS $p0 AND id>$p1 ORDER BY id LIMIT $p2
            """,identity,cursor,size+1);
        using var reader=command.ExecuteReader();
        var rows=new List<HistoryMember>(size);
        while(reader.Read())
        {
            if(rows.Count==size) return new HistoryPage<HistoryMember>(rows,rows[^1].Cursor.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var source=Sources[reader.GetInt32(1)];
            var data=Decode<MemberData>(reader.GetString(4));
            rows.Add(new(reader.GetInt64(0),new(source.Origin.Identity,reader.GetInt64(2)),source.Origin.Definition.RecordPath!,reader.GetInt64(3),
                data.Key,(HistoryKeyStatus)reader.GetInt32(5),reader.GetBoolean(6),data.Original));
        }
        return new HistoryPage<HistoryMember>(rows,null);
    });

    public IndexSearch RecordNavigation(CancellationToken cancellation=default)
    {
        RequireActive(cancellation);
        pins.Search.CheckComparisonLease(cancellation);
        return pins.Search;
    }

    private T Read<T>(CancellationToken cancellation,Func<T> read)
    {
        RequireActive(cancellation);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation,closing.Token,pins.Expiration);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        var token=deadline.Token;
        gate.Wait(token);
        try
        {
            RequireActive(cancellation);
            pins.Search.CheckComparisonLease(token);
            temporary.Interrupt(token);
            var result=read();
            token.ThrowIfCancellationRequested();
            return result;
        }
        catch(Exception) when(token.IsCancellationRequested)
        {
            RequireActive(cancellation);
            throw new TimeoutException("ComparisonTime");
        }
        finally {temporary.ClearInterrupt();gate.Release();}
    }

    private static void ValidatePage(int size)
    {
        if(size is <1 or >ComparisonSession.PageLimit) throw new ArgumentOutOfRangeException(nameof(size));
    }

    private static T Decode<T>(string json)=>JsonSerializer.Deserialize<T>(json)??throw new InvalidDataException("HistoryData");

    private void RequireActive(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        closing.Token.ThrowIfCancellationRequested();
        if(LeaseExpired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
    }

    public ValueTask DisposeAsync()
    {
        lock(disposeGate) return new(disposal??=Release());
    }

    private async Task Release()
    {
        await closing.CancelAsync().ConfigureAwait(false);
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            try {await pins.Release().ConfigureAwait(false);}
            catch(Exception error)
            {
                try {temporary.Dispose();}
                catch(Exception cleanup) {error.Data["AnalyticalCleanup"]=cleanup.GetType().Name;}
                throw;
            }
            temporary.Dispose();
        }
        finally {gate.Release();}
    }
}
