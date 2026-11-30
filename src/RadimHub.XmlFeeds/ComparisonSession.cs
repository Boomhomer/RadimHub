using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    public ComparisonSession Compare(ComparisonRequest request,IProgress<ComparisonStage>? progress=null,
        CancellationToken cancellation=default) => ComparisonSession.Run(this,request,progress,cancellation,new());
}

internal sealed record ComparisonBudget(int Records=250_000,int PayloadBytes=96<<20,int Batch=256,
    TimeSpan? Lease=null, TimeSpan? Renewal=null, TimeSpan? Duration=null, TimeSpan? ResultDuration=null,
    int ResultBatch=64,Action<ComparisonStage>? SqlStep=null,int ResultGroups=int.MaxValue);

/// <summary>One bounded comparison over immutable, pinned index generations.</summary>
public sealed class ComparisonSession : IAsyncDisposable
{
    public const int FeedLimit=32, IdentityLimit=4, FieldLimit=12, PageLimit=64;
    private readonly IndexSearch pins;
    private readonly AnalyticalStore temporary;
    private Session store=>temporary.Session;
    private readonly ComparisonRequest request;
    private readonly Dictionary<Guid,SemanticField> fields;
    private readonly SemaphoreSlim gate=new(1);
    private readonly CancellationTokenSource closing=new(), expired=new();
    private readonly Task renewal;
    private readonly object disposeGate=new();
    private Task? disposal;
    private ComparisonSource[] sources=[];
    public IReadOnlyList<ComparisonSource> Sources {get;private set;}=[];
    public ComparisonSummary Summary {get;private set;}=new(0,0,0,0,0,0,0,0,0,0,null);
    public bool LeaseExpired=>expired.IsCancellationRequested || pins.LeaseExpired;
    public long TemporaryBytes {get;private set;}

    private ComparisonSession(IndexSearch pins,AnalyticalStore temporary,ComparisonRequest request,
        Dictionary<Guid,SemanticField> fields,TimeSpan lease,TimeSpan interval)
    {
        this.pins=pins;
        this.temporary=temporary;
        this.request=request;
        this.fields=fields;
        renewal=Task.Run(()=>Renew(lease,interval));
    }

    internal static ComparisonSession Run(FeedCatalog catalog,ComparisonRequest request,IProgress<ComparisonStage>? progress,
        CancellationToken cancellation,ComparisonBudget budget)
    {
        progress?.Report(ComparisonStage.Scope);
        var schema=catalog.ReadSemanticSchema();
        var fields=schema.Fields.ToDictionary(f=>f.Id);
        var price=request.Price??new();
        if(price.Currency==null)
            price=price with {Currency=schema.Fields.FirstOrDefault(f=>!f.Archived && f.Key=="currency")?.Id};
        request=request with {Identity=request.Identity.ToArray(),Fields=request.Fields.ToArray(),Price=price};
        Validate(request,fields);
        var lease=budget.Lease??TimeSpan.FromMinutes(3);
        var interval=budget.Renewal??TimeSpan.FromSeconds(25);
        var pinned=catalog.PinComparison(request.Scope,lease,cancellation);
        AnalyticalStore? db=null;
        ComparisonSession? result=null;
        try
        {
            db=AnalyticalStore.Open(catalog.Root);
            result=new(pinned,db,request,fields,lease,interval);
            result.Materialize(progress,cancellation,budget,schema.Fields.FirstOrDefault(f=>!f.Archived && f.Key=="name")?.Id);
            return result;
        }
        catch(Exception error)
        {
            try
            {
                if(result!=null) result.DisposeAsync().AsTask().GetAwaiter().GetResult();
                else {try {pinned.Dispose();} finally {db?.Dispose();}}
            }
            catch(Exception cleanup) {error.Data["AnalyticalCleanup"]=cleanup.GetType().Name;}
            if(error is SqliteException {SqliteErrorCode:13}) throw new IOException("ComparisonStorage",error);
            throw;
        }
    }

    private static void Validate(ComparisonRequest request,Dictionary<Guid,SemanticField> fields)
    {
        if(request.Identity.Length is <1 or >IdentityLimit || request.Identity.Distinct().Count()!=request.Identity.Length ||
            request.Fields.Length>FieldLimit || request.Fields.Distinct().Count()!=request.Fields.Length ||
            request.Identity.Any(id=>fields.GetValueOrDefault(id)?.Type!=Interpretation.Text) || request.Fields.Any(id=>!fields.ContainsKey(id)) ||
            request.AbsoluteTolerance<0 || request.RelativeTolerance<0 ||
            new[]{request.Price?.Currency,request.Price?.TaxBasis,request.Price?.QuantityBasis}.OfType<Guid>().Any(id=>!fields.ContainsKey(id)) ||
            new[]{request.Price?.AssumeCurrency,request.Price?.AssumeTaxBasis,request.Price?.AssumeQuantityBasis}.OfType<string>()
                .Any(s=>s.Length>64 || s.Any(char.IsControl))) throw new ArgumentException("ComparisonConfiguration");
    }

    private void Materialize(IProgress<ComparisonStage>? progress,CancellationToken cancellation,ComparisonBudget budget,Guid? title)
    {
        using var active=CancellationTokenSource.CreateLinkedTokenSource(cancellation,expired.Token);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(active.Token);
        deadline.CancelAfter(budget.Duration??TimeSpan.FromMinutes(2));
        var ct=deadline.Token;
        var extra=new[]{title,request.Price?.Currency,request.Price?.TaxBasis,request.Price?.QuantityBasis}.OfType<Guid>();
        var used=request.Identity.Concat(request.Fields).Concat(extra).Distinct().ToArray();
        string packed=FeedCatalog.Pack(used);
        sources=pins.ComparisonOrigins(ct).Select(entry=>Describe(entry,used)).ToArray();
        if(request.Reference is Guid reference && sources.All(s=>s.Feed!=reference)) throw new ArgumentException("ComparisonReference");
        store.Exec("""
            CREATE TABLE members(id INTEGER PRIMARY KEY, k TEXT NOT NULL, feed INTEGER NOT NULL, ordinal INTEGER NOT NULL,
                occurrence INTEGER NOT NULL, data TEXT NOT NULL);
            CREATE INDEX compare_members ON members(k,id);
            CREATE TABLE results(k TEXT PRIMARY KEY, identity TEXT NOT NULL, name TEXT, titleFeed INTEGER, feeds INTEGER NOT NULL,
                records INTEGER NOT NULL, diffs INTEGER NOT NULL, ambiguous INTEGER NOT NULL, incomplete INTEGER NOT NULL,
                covered INTEGER NOT NULL, reference INTEGER, refonly INTEGER NOT NULL, price TEXT,
                conditional INTEGER NOT NULL, verified INTEGER NOT NULL) WITHOUT ROWID;
            """);
        long total=0,bytes=0;
        string? inputLimit=null,resultLimit=null;
        progress?.Report(ComparisonStage.Identities);
        for(int f=0;f<sources.Length && inputLimit==null;f++)
        {
            var source=sources[f];
            if(!source.Searched) continue;
            long after=0,read=0,usable=0,ambiguous=0,missing=0;
            bool exhausted=false;
            while(inputLimit==null)
            {
                var saved=(total,bytes,read,usable,ambiguous,missing);
                temporary.Interrupt(ct,budget.SqlStep==null?null:()=>budget.SqlStep(ComparisonStage.Identities));
                try
                {
                    int readNow=temporary.Chunk(ct,()=>
                    {
                        using var insert=store.Command("INSERT INTO members(k,feed,ordinal,occurrence,data) VALUES($p0,$p1,$p2,$p3,$p4)","",0,0,0,"");
                        insert.Prepare();
                        return pins.ReadComparison(source.Origin!.Identity,source.Origin.Definition.RecordPath!,packed,
                            after,budget.Batch,row=>Add(row,insert),ct);
                    });
                    if(readNow<budget.Batch && inputLimit==null) {exhausted=true;break;}
                }
                catch(Exception error) when(Limit(error,ct,active.Token) is not null)
                {
                    (total,bytes,read,usable,ambiguous,missing)=saved;
                    inputLimit=Limit(error,ct,active.Token);
                }
                catch(Exception) when(active.IsCancellationRequested) {RequireActive(cancellation);throw;}
                finally {temporary.ClearInterrupt();}
            }
            sources[f]=source with {Records=read,Usable=usable,AmbiguousKeys=ambiguous,MissingKeys=missing,Exhausted=exhausted};

            void Add(ComparisonInput row,SqliteCommand insert)
            {
                if(inputLimit!=null) return;
                if(total>=budget.Records) {inputLimit="Records";return;}
                var (parts,conflict)=ComparisonRules.Key(row,request);
                if(parts!=null)
                {
                    string key=FeedCatalog.Pack(parts.Select(x=>x.Value));
                    string data=FeedCatalog.Pack(new ComparisonPayload(parts,row.Values));
                    bytes+=System.Text.Encoding.UTF8.GetByteCount(data)+2L*System.Text.Encoding.UTF8.GetByteCount(key)+192;
                    if(bytes>budget.PayloadBytes) {inputLimit="Storage";return;}
                    insert.Parameters[0].Value=key;
                    insert.Parameters[1].Value=f;
                    insert.Parameters[2].Value=row.Ordinal;
                    insert.Parameters[3].Value=row.Occurrence;
                    insert.Parameters[4].Value=data;
                    insert.ExecuteNonQuery();
                    usable++;
                }
                else if(conflict) ambiguous++;
                else missing++;
                total++;read++;after=row.Ordinal;
            }
        }
        RequireActive(cancellation);
        Sources=Array.AsReadOnly(sources);
        int covered=sources.Count(s=>s.FullyCovered);
        long unique=0,one=0,many=0,inAll=0,ambiguousGroups=0,conditional=0,partial=0;
        progress?.Report(ComparisonStage.Values);
        using var finalize=CancellationTokenSource.CreateLinkedTokenSource(active.Token);
        if(budget.ResultDuration==TimeSpan.Zero) finalize.Cancel();
        else finalize.CancelAfter(budget.ResultDuration??TimeSpan.FromSeconds(30));
        string afterKey="";
        while(resultLimit==null)
        {
            temporary.Interrupt(finalize.Token,budget.SqlStep==null?null:()=>budget.SqlStep(ComparisonStage.Values));
            try
            {
                int batch=(int)Math.Min(budget.ResultBatch,budget.ResultGroups-unique);
                var keys=store.Strings("SELECT DISTINCT k FROM members WHERE k>$p0 ORDER BY k LIMIT $p1",afterKey,Math.Max(1,batch));
                if(keys.Count==0) break;
                if(batch==0) {resultLimit="Groups";break;}
                var scored=Score(afterKey,keys[^1],finalize.Token);
                temporary.Chunk(finalize.Token,()=>
                {
                    using var write=store.Command("INSERT INTO results VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,$p8,$p9,$p10,$p11,$p12,$p13,$p14)",
                        "","",null,null,0,0,0,false,false,false,null,false,null,false,0);
                    write.Prepare();
                    foreach(var row in scored)
                    {
                        finalize.Token.ThrowIfCancellationRequested();
                        for(int p=0;p<row.Length;p++) write.Parameters[p].Value=row[p]??DBNull.Value;
                        write.ExecuteNonQuery();
                    }
                    return true;
                });
                afterKey=keys[^1];
                foreach(var row in scored)
                {
                    unique++;
                    if((int)row[4]! == 1) one++;else many++;
                    if((bool)row[9]!) inAll++;
                    if((bool)row[7]!) ambiguousGroups++;
                    if((bool)row[13]!) conditional++;
                    if((bool)row[8]!) partial++;
                }
                if(keys.Count<batch) break;
            }
            catch(Exception error) when(Limit(error,finalize.Token,active.Token) is not null)
            {resultLimit=Limit(error,finalize.Token,active.Token);}
            catch(Exception) when(active.IsCancellationRequested) {RequireActive(cancellation);throw;}
            finally {temporary.ClearInterrupt();}
        }
        RequireActive(cancellation);
        progress?.Report(ComparisonStage.Results);
        TemporaryBytes=temporary.Bytes;
        Summary=new(sources.Length,sources.Count(s=>s.Records>0 || s.Exhausted),total,sources.Sum(x=>x.Usable),unique,one,many,inAll,
            ambiguousGroups,total-sources.Sum(x=>x.Usable),inputLimit??resultLimit,inputLimit,resultLimit,conditional,partial);
        progress?.Report(Summary.Limit==null?ComparisonStage.Complete:ComparisonStage.Partial);

        List<object?[]> Score(string after,string through,CancellationToken token)
        {
            var result=new List<object?[]>();
            using var query=store.Command("SELECT k,feed,data FROM members WHERE k>$p0 AND k<=$p1 ORDER BY k,id",after,through);
            using var reader=query.ExecuteReader();
            var counts=new long[sources.Length];
            var payload=new ComparisonPayload?[sources.Length];
            string? current=null;
            while(reader.Read())
            {
                token.ThrowIfCancellationRequested();
                string key=reader.GetString(0);
                if(key!=current)
                {
                    if(current!=null) result.Add(Row(current));
                    Array.Clear(counts);Array.Clear(payload);
                    current=key;
                }
                int feed=reader.GetInt32(1);
                if(++counts[feed]==1) payload[feed]=Decode<ComparisonPayload>(reader.GetString(2));
                else payload[feed]=null;
            }
            if(current!=null) result.Add(Row(current));
            return result;

            object?[] Row(string key)
            {
                int feeds=counts.Count(n=>n>0);
                bool ambiguous=counts.Any(n=>n>1);
                bool all=covered>0 && sources.Select((s,i)=>!s.FullyCovered || counts[i]>0).All(x=>x);
                var compared=CompareFields(counts,payload);
                int reference=request.Reference is Guid r?Array.FindIndex(sources,x=>x.Feed==r):-1;
                int named=reference>=0 && Title(reference)!=null?reference:
                    Enumerable.Range(0,sources.Length).FirstOrDefault(i=>Title(i)!=null,-1);
                var price=compared.Where(x=>fields[x.Id].Category=="price").SelectMany(x=>x.Ranges).FirstOrDefault();
                return [key,DisplayKey(key),named<0?null:Title(named),named<0?null:named,feeds,counts.Sum(),
                    compared.Count(x=>x.OutsideTolerance),ambiguous,RowIncomplete(counts,compared),all,
                    reference<0?null:(int)Presence(sources[reference],counts[reference]),
                    reference>=0 && counts[reference]>0 && feeds==1 && sources.Where((_,i)=>i!=reference).All(s=>s.IdentityComplete),
                    price==null?null:$"{price.Low}–{price.High} {price.Basis}"+(price.Conditional?" *":""),
                    compared.Any(x=>x.Conditional),compared.Count(x=>x.VerifiedOutsideTolerance)];

                string? Title(int i)=>title is Guid id && sources[i].Fields.GetValueOrDefault(id)==ComparisonFieldCoverage.Indexed &&
                    payload[i]?.Values.GetValueOrDefault(id) is {InterpretedLimited:false,Interpreted:[var text]} && text.Length>0?text:null;
            }
        }
    }

    private ComparisonField[] CompareFields(long[] counts,ComparisonPayload?[] payload)=>
        request.Fields.Select(id=>ComparisonRules.Compare(fields[id],request,sources,counts,payload)).ToArray();

    private bool RowIncomplete(long[] counts,ComparisonField[] compared)=>counts.Any(n=>n>1) ||
        sources.Any(s=>!s.FullyCovered) || compared.Any(x=>x.State==ComparisonValueState.Incomparable ||
            x.Cells.Any(c=>c.State is not (ComparisonValueState.Equal or ComparisonValueState.Different)));

    internal static string? Limit(Exception error,CancellationToken deadline,CancellationToken active)=>
        active.IsCancellationRequested?null:
        error is SqliteException {SqliteErrorCode:13}?"Storage":
        deadline.IsCancellationRequested || error is TimeoutException?"Time":null;

    private ComparisonSource Describe((Guid Feed,string Name,SearchOrigin? Origin,bool Older,bool Candidate,bool Review) entry,Guid[] used)
    {
        var plan=entry.Origin?.Revision?.Plan;
        var mode=entry.Origin?.Definition.Mode;
        var bindings=plan?.Fields.ToDictionary(x=>x.FieldId)??[];
        var availability=new Dictionary<Guid,ComparisonFieldCoverage>();
        foreach(Guid id in used)
        {
            var field=fields[id];
            if(mode==IndexMode.Structural) {availability[id]=ComparisonFieldCoverage.Missing;continue;}
            if(bindings.TryGetValue(id,out var binding) && (entry.Origin?.Definition.Fields?.Contains(id)??true))
            {availability[id]=field.Accepts(binding)?ComparisonFieldCoverage.Indexed:ComparisonFieldCoverage.Incompatible;continue;}
            bool replaced=Ancestors(field).Any(bindings.ContainsKey) || bindings.Keys.Any(other=>
                fields.TryGetValue(other,out var definition) && Ancestors(definition).Contains(id));
            availability[id]=replaced?ComparisonFieldCoverage.Incompatible:ComparisonFieldCoverage.Missing;
        }
        var state=entry.Origin==null?ComparisonCoverage.NoIndex:mode==IndexMode.Structural?ComparisonCoverage.StructureOnly:
            request.Identity.Any(id=>availability[id]==ComparisonFieldCoverage.Incompatible)?ComparisonCoverage.IncompatibleIdentity:
            entry.Origin.Definition.RecordPath==null || request.Identity.Any(id=>availability[id]!=ComparisonFieldCoverage.Indexed)?ComparisonCoverage.MissingIdentity:
            request.Fields.Any(id=>availability[id]!=ComparisonFieldCoverage.Indexed)?ComparisonCoverage.Partial:ComparisonCoverage.Complete;
        return new(entry.Feed,entry.Name,entry.Origin,state,new System.Collections.ObjectModel.ReadOnlyDictionary<Guid,ComparisonFieldCoverage>(availability),
            entry.Older,entry.Candidate,entry.Review);

        IEnumerable<Guid> Ancestors(SemanticField current)
        {
            var visited=new HashSet<Guid>{current.Id};
            while(current.Previous is Guid id && visited.Add(id) && fields.TryGetValue(id,out var prior))
            {
                yield return id;
                current=prior;
            }
        }
    }

    public ComparisonPage Page(ComparisonFilter filter=ComparisonFilter.All,string? identity=null,string? after=null,
        int size=40,CancellationToken cancellation=default) => Read<ComparisonPage>(cancellation,()=>
    {
        if(size is <1 or >PageLimit || identity?.Length>512 || after?.Length>16_384) throw new ArgumentOutOfRangeException(nameof(size));
        string condition=filter switch
        {
            ComparisonFilter.All=>"1",ComparisonFilter.SingleFeed=>"feeds=1",ComparisonFilter.MultipleFeeds=>"feeds>1",
            ComparisonFilter.AllCovered=>"covered=1",ComparisonFilter.Differences=>"diffs>0",
            ComparisonFilter.NoDifferences=>"diffs=0 AND incomplete=0 AND conditional=0 AND feeds>1",ComparisonFilter.Ambiguous=>"ambiguous=1",
            ComparisonFilter.Incomplete=>"incomplete=1",ComparisonFilter.MissingReference=>$"reference={(int)ComparisonPresence.Absent}",
            ComparisonFilter.ReferenceOnly=>"refonly=1",
            ComparisonFilter.Conditional=>"conditional=1",ComparisonFilter.VerifiedDifferences=>"verified>0",
            _=>throw new ArgumentOutOfRangeException(nameof(filter))
        };
        using var query=store.Command($"""
            SELECT k,identity,name,titleFeed,feeds,records,diffs,ambiguous,incomplete,covered,reference,price,conditional,verified FROM results
            WHERE k>$p0 AND {condition} AND ($p1='' OR instr(identity,$p1)>0) ORDER BY k LIMIT $p2
            """,after??"",(request.IgnoreCase?identity?.ToUpperInvariant():identity)??"",size+1);
        using var rows=query.ExecuteReader();
        var found=new List<ComparisonRow>();
        while(rows.Read())
        {
            if(found.Count==size) return new(found,found[^1].Cursor);
            found.Add(new(rows.GetString(0),rows.GetString(1),rows.IsDBNull(2)?null:rows.GetString(2),
                rows.IsDBNull(3)?null:sources[rows.GetInt32(3)].Feed,rows.GetInt32(4),rows.GetInt64(5),rows.GetInt32(6),
                rows.GetBoolean(7),rows.GetBoolean(8),rows.GetBoolean(9),
                rows.IsDBNull(10)?null:(ComparisonPresence)rows.GetInt32(10),rows.IsDBNull(11)?null:rows.GetString(11),
                rows.GetBoolean(12),rows.GetInt32(13)));
        }
        return new(found,null);
    });

    public ComparisonDetail Detail(string key,CancellationToken cancellation=default) => Read<ComparisonDetail>(cancellation,()=>
    {
        if(store.One("SELECT 1 FROM results WHERE k=$p0",key)==null) throw new KeyNotFoundException("ComparisonIdentity");
        var counts=new long[sources.Length];
        var payloads=new ComparisonPayload?[sources.Length];
        using var countsQuery=store.Command("""
            SELECT feed,count(*),CASE WHEN count(*)=1 THEN min(id) END FROM members WHERE k=$p0 GROUP BY feed
            """,key);
        using var rows=countsQuery.ExecuteReader();
        using var data=store.Command("SELECT data FROM members WHERE id=$p0",0);
        while(rows.Read())
        {
            int i=rows.GetInt32(0);
            counts[i]=rows.GetInt64(1);
            if(rows.IsDBNull(2)) continue;
            data.Parameters[0].Value=rows.GetInt64(2);
            payloads[i]=Decode<ComparisonPayload>((string)data.ExecuteScalar()!);
        }
        if(counts.Sum()==0) throw new KeyNotFoundException("ComparisonIdentity");
        var compared=CompareFields(counts,payloads);
        return new(sources.Select((x,i)=>new ComparisonMembership(x,Presence(x,counts[i]),counts[i])).ToArray(),
            compared,RowIncomplete(counts,compared),compared.Any(x=>x.Conditional));
    });

    public ComparisonMemberPage Members(string key,long after=0,int size=40,CancellationToken cancellation=default) => Read<ComparisonMemberPage>(cancellation,()=>
    {
        if(size is <1 or >PageLimit || after<0) throw new ArgumentOutOfRangeException(nameof(size));
        using var cmd=store.Command("SELECT id,feed,ordinal,occurrence,data FROM members WHERE k=$p0 AND id>$p1 ORDER BY id LIMIT $p2",key,after,size+1);
        using var rows=cmd.ExecuteReader();
        var found=new List<ComparisonMember>();
        while(rows.Read())
        {
            if(found.Count==size) return new(found,found[^1].Cursor);
            var origin=sources[rows.GetInt32(1)].Origin!;
            found.Add(new(rows.GetInt64(0),new(origin.Identity,rows.GetInt64(2)),origin.Definition.RecordPath!,rows.GetInt64(3),
                Decode<ComparisonPayload>(rows.GetString(4)).Key));
        }
        return new(found,null);
    });

    /// <summary>Borrow the existing record navigation while the comparison session is open.</summary>
    public IndexSearch RecordNavigation(CancellationToken cancellation=default)
    {
        RequireActive(cancellation);
        pins.CheckComparisonLease(cancellation);
        return pins;
    }

    private T Read<T>(CancellationToken cancellation,Func<T> action)
    {
        RequireActive(cancellation);
        using var read=CancellationTokenSource.CreateLinkedTokenSource(cancellation,closing.Token,expired.Token);
        read.CancelAfter(TimeSpan.FromSeconds(15));
        var token=read.Token;
        gate.Wait(token);
        try
        {
            RequireActive(cancellation);
            pins.CheckComparisonLease(token);
            temporary.Interrupt(token);
            var result=action();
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

    private static ComparisonPresence Presence(ComparisonSource source,long count)=>count>1?ComparisonPresence.Ambiguous:
        count==1?ComparisonPresence.Present:source.IdentityComplete?ComparisonPresence.Absent:
        source.Searched && (source.Records>0 || source.Exhausted)?ComparisonPresence.NotFoundInPart:ComparisonPresence.Unknown;
    private static string DisplayKey(string key)
    {
        var parts=Decode<string[]>(key);
        return parts.Length==1?parts[0]:string.Join(" + ",parts.Select(p=>$"„{p.Replace("„","„„",StringComparison.Ordinal).Replace("“","““",StringComparison.Ordinal)}“"));
    }
    private static T Decode<T>(string data)=>JsonSerializer.Deserialize<T>(data)??throw new InvalidDataException("ComparisonData");

    private void RequireActive(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        closing.Token.ThrowIfCancellationRequested();
        if(LeaseExpired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
    }

    private async Task Renew(TimeSpan lease,TimeSpan interval)
    {
        using var timer=new PeriodicTimer(interval);
        try
        {
            while(await timer.WaitForNextTickAsync(closing.Token).ConfigureAwait(false))
            {
                while(!pins.TryRenew(lease,closing.Token))
                {
                    if(pins.LeaseExpired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
                    await Task.Delay(250,closing.Token).ConfigureAwait(false);
                }
            }
        }
        catch(OperationCanceledException) when(closing.IsCancellationRequested) { }
        catch(Exception) {await expired.CancelAsync().ConfigureAwait(false);}
    }

    public ValueTask DisposeAsync()
    {
        lock(disposeGate) return new(disposal??=Release());
    }

    private async Task Release()
    {
        await closing.CancelAsync().ConfigureAwait(false);
        await renewal.ConfigureAwait(false);
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            try {await Task.Run(pins.Dispose).ConfigureAwait(false);}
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
