using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    public QualitySession CheckQuality(QualityRequest request,IProgress<ComparisonStage>? progress=null,
        CancellationToken cancellation=default)=>QualitySession.Run(this,request,progress,cancellation,new());
}

internal sealed record QualityBudget(int Records=250_000,int Findings=60_000,int PayloadBytes=96<<20,int Batch=256,
    TimeSpan? Duration=null,TimeSpan? ResultDuration=null,Action<ComparisonStage>? SqlStep=null);

/// <summary>Quality checks over one immutable scope of pinned index generations.</summary>
public sealed partial class QualitySession : IAsyncDisposable
{
    public const int RuleLimit=32, PageLimit=64;
    private readonly AnalyticalPins lease;
    private readonly AnalyticalStore temporary;
    private readonly CancellationTokenSource closing=new();
    private readonly SemaphoreSlim gate=new(1);
    private readonly object disposeGate=new();
    private readonly Dictionary<Guid,SemanticField> schema;
    private readonly QualityRule[] rules;
    private readonly QualityRequest request;
    private readonly QualitySource[] sources;
    private readonly Counts[,] counts;
    private Task? disposal;
    private Session Store=>temporary.Session;
    public IReadOnlyList<QualitySource> Sources {get;}
    public QualitySummary Summary {get;private set;}=new(0,0,0,0,0,0,0,0,0,0,0,0,0,null,null);
    public long TemporaryBytes {get;private set;}
    public bool LeaseExpired=>lease.Expired;

    private struct Counts
    {
        internal long Evaluated,Passed,Findings,Conditional,Unavailable,Stored,StoredUnavailable,HiddenUnavailable;
        internal bool LowerBound;
        internal readonly QualityFindingCounts Availability=>new(Findings,Stored,Unavailable,StoredUnavailable,HiddenUnavailable);
        internal void Add(Counts next)
        {
            Evaluated+=next.Evaluated; Passed+=next.Passed; Findings+=next.Findings;
            Conditional+=next.Conditional; Unavailable+=next.Unavailable;
            Stored+=next.Stored; StoredUnavailable+=next.StoredUnavailable; HiddenUnavailable+=next.HiddenUnavailable;
            LowerBound|=next.LowerBound;
        }
        internal void Record(QualityEvaluation outcome,bool showUnavailable)
        {
            if(outcome.Certainty==QualityCertainty.Unavailable)
            {
                Unavailable++;
                if(!showUnavailable) HiddenUnavailable++;
                return;
            }
            Evaluated++;
            if(outcome.Code==null) Passed++;
            else
            {
                Findings++;
                if(outcome.Certainty==QualityCertainty.Conditional) Conditional++;
            }
        }
    }

    internal sealed record Evidence(string[] Values,QualityValueCoverage Coverage)
    {
        public RadimHub.XmlProcessing.IndexedOmission[]? Omissions { get; init; }
    }

    private QualitySession(AnalyticalPins lease,AnalyticalStore temporary,Dictionary<Guid,SemanticField> schema,
        QualityRequest request,QualitySource[] sources)
    {
        this.lease=lease;
        this.temporary=temporary;
        this.schema=schema;
        this.request=request;
        this.sources=sources;
        rules=request.Rules;
        counts=new Counts[sources.Length,rules.Length];
        Sources=Array.AsReadOnly(sources);
    }

    internal static QualitySession Run(FeedCatalog catalog,QualityRequest input,IProgress<ComparisonStage>? progress,
        CancellationToken cancellation,QualityBudget budget)
    {
        progress?.Report(ComparisonStage.Scope);
        var semantic=catalog.ReadSemanticSchema();
        var fields=semantic.Fields.ToDictionary(f=>f.Id);
        new QualityConfiguration(1,input.Rules).Validate();
        var active=input.Rules.Where(x=>x.Enabled).ToArray();
        Guid? currency=semantic.Fields.FirstOrDefault(f=>!f.Archived && f.Key=="currency")?.Id;
        var price=WithCurrency(input.Price??new());
        if(active.Length>RuleLimit || active.Length==0 && !input.DuplicateAnalysis ||
            input.Identity.Length>ComparisonSession.IdentityLimit || input.Identity.Distinct().Count()!=input.Identity.Length ||
            input.DuplicateAnalysis && input.Identity.Length==0 || input.Identity.Any(id=>fields.GetValueOrDefault(id)?.Type!=Interpretation.Text) ||
            QualityPresets.InvalidPrice(price))
            throw new ArgumentException("QualityConfiguration");
        if(active.Select(rule=>QualityPresets.Invalid(rule,semantic)).FirstOrDefault(error=>error!=null) is string diagnostic)
            throw new ArgumentException(diagnostic);
        active=active.Select(r=>r with {Price=r.Price==null?null:WithCurrency(r.Price),
            OtherPrice=r.OtherPrice==null?null:WithCurrency(r.OtherPrice)}).ToArray();
        var used=active.SelectMany(r=>r.Fields).Concat(input.Identity)
            .Concat(active.SelectMany(r=>PriceFields(r.Price).Concat(PriceFields(r.OtherPrice)))).Concat(PriceFields(price)).Distinct().ToArray();
        if(used.Any(id=>!fields.ContainsKey(id))) throw new ArgumentException("QualityConfiguration");
        // Copy the boundary configuration so callers cannot mutate the definition of a running check.
        var request=input with {Identity=input.Identity.ToArray(),Rules=active.Select(r=>r with
            {Fields=r.Fields.ToArray(),Values=r.Values?.ToArray(),GtinLengths=r.GtinLengths?.ToArray()}).ToArray(),Price=price};
        var lifetime=TimeSpan.FromMinutes(3);
        var pinned=catalog.PinComparison(request.Scope,lifetime,cancellation);
        AnalyticalPins? lease=null;
        AnalyticalStore? temporary=null;
        QualitySession? result=null;
        try
        {
            lease=new(pinned,lifetime,TimeSpan.FromSeconds(25));
            temporary=AnalyticalStore.Open(catalog.Root);
            var sources=pinned.ComparisonOrigins(cancellation).Select(e=>new QualitySource(e.Feed,e.Name,e.Origin,
                new ReadOnlyDictionary<Guid,QualityFieldCoverage>(used.ToDictionary(id=>id,id=>AnalyticalFields.Coverage(e.Origin,fields[id],fields))),
                e.Origin?.Definition is {Mode:not IndexMode.Structural,RecordPath:not null},e.Older,e.Candidate,e.Review)).ToArray();
            result=new(lease,temporary,fields,request,sources);
            result.Materialize(FeedCatalog.Pack(used),progress,cancellation,budget);
            return result;
        }
        catch(Exception error)
        {
            try
            {
                if(result!=null) result.DisposeAsync().AsTask().GetAwaiter().GetResult();
                else
                {
                    try {if(lease==null) pinned.Dispose(); else lease.Release().GetAwaiter().GetResult();}
                    finally {temporary?.Dispose();}
                }
            }
            catch(Exception cleanup) {error.Data["AnalyticalCleanup"]=cleanup.GetType().Name;}
            throw;
        }
        ComparisonPriceContext WithCurrency(ComparisonPriceContext context)=>context.Currency==null?context with {Currency=currency}:context;
    }

    private static IEnumerable<Guid> PriceFields(ComparisonPriceContext? context)=>
        new[]{context?.Currency,context?.TaxBasis,context?.QuantityBasis}.OfType<Guid>();

    private void Materialize(string fields,IProgress<ComparisonStage>? progress,CancellationToken cancellation,QualityBudget budget)
    {
        Store.Exec("""
            CREATE TABLE records(id INTEGER PRIMARY KEY, feed INTEGER NOT NULL, ordinal INTEGER NOT NULL, occurrence INTEGER NOT NULL,
                identity TEXT, originals TEXT NOT NULL, affected INTEGER NOT NULL);
            CREATE TABLE members(rule INTEGER NOT NULL, k TEXT NOT NULL, feed INTEGER NOT NULL, record INTEGER NOT NULL,
                originals TEXT NOT NULL, interpreted TEXT NOT NULL,
                PRIMARY KEY(rule,k,feed,record)) WITHOUT ROWID;
            CREATE INDEX members_by_record ON members(rule,k,record);
            CREATE TABLE groups(id INTEGER PRIMARY KEY, rule INTEGER NOT NULL, k TEXT NOT NULL, feed INTEGER, records INTEGER NOT NULL, feeds INTEGER NOT NULL);
            CREATE TABLE findings(id INTEGER PRIMARY KEY, rule INTEGER NOT NULL, feed INTEGER NOT NULL, record INTEGER NOT NULL,
                certainty INTEGER NOT NULL, code TEXT NOT NULL, original TEXT NOT NULL, interpreted TEXT NOT NULL, context TEXT, grp INTEGER);
            """);
        using var active=CancellationTokenSource.CreateLinkedTokenSource(cancellation,lease.Expiration);
        using var input=CancellationTokenSource.CreateLinkedTokenSource(active.Token);
        input.CancelAfter(budget.Duration??TimeSpan.FromMinutes(2));
        long recordCount=0,findingCount=0,payload=0,identityUnavailable=0;
        bool findingCap=false;
        string? inputLimit=null,resultLimit=null;
        progress?.Report(ComparisonStage.Identities);
        for(int f=0;f<sources.Length && inputLimit==null;f++)
        {
            var source=sources[f];
            if(!source.Searchable) continue;
            var coverage=source.Fields.ToDictionary(pair=>pair.Key,pair=>AnalyticalFields.ForComparison(pair.Value));
            long after=0;
            while(inputLimit==null)
            {
                var staged=new Counts[rules.Length];
                var next=source;
                long bytes=payload,records=recordCount,findings=findingCount,unusable=identityUnavailable;
                bool capped=findingCap;
                string? stop=null;
                Interrupt(input.Token,ComparisonStage.Identities,budget);
                try
                {
                    int read=temporary.Chunk(input.Token,()=>
                    {
                        using var rec=Store.Command("INSERT INTO records VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6)",0,0,0,0,null,"",false);
                        using var member=Store.Command("INSERT INTO members VALUES($p0,$p1,$p2,$p3,$p4,$p5)",0,"",0,0,"","");
                        using var finding=Store.Command("INSERT INTO findings VALUES(NULL,$p0,$p1,$p2,$p3,$p4,$p5,$p6,$p7,NULL)",0,0,0,0,"","","",null);
                        rec.Prepare(); member.Prepare(); finding.Prepare();
                        return lease.Search.ReadComparison(source.Origin!.Identity,source.Origin.Definition.RecordPath!,fields,
                            after,budget.Batch,Accept,input.Token);

                        void Accept(ComparisonInput row)
                        {
                            if(stop!=null) return;
                            input.Token.ThrowIfCancellationRequested();
                            if(records>=budget.Records) {stop="Records";return;}
                            var key=Key(row,request.Identity,source,request.IgnoreCase,request.TrimIdentity);
                            string? identity=key.Parts==null?null:Display(key.Parts);
                            var keyData=request.Identity.Select(id=>row.Values.GetValueOrDefault(id)).ToArray();
                            string originals=FeedCatalog.Pack(Bounded(keyData,true,key.Status=="UncoveredKey"));
                            var newMembers=new List<(int Rule,string Key,string Originals,string Interpreted)>();
                            var newFindings=new List<(int Rule,QualityEvaluation Outcome,string Original,string Interpreted,string? Context)>();
                            var outcomes=new QualityEvaluation[rules.Length];
                            if(request.DuplicateAnalysis)
                            {
                                string interpreted=FeedCatalog.Pack(Bounded(keyData,false,key.Status=="UncoveredKey"));
                                if(key.Parts!=null) newMembers.Add((0,FeedCatalog.Pack(key.Parts),originals,interpreted));
                                if(key.Repeated && Reserve()) newFindings.Add((0,new("RepeatedIdentifier"),originals,interpreted,null));
                                if(key.Status!=null && Reserve()) newFindings.Add((0,new(key.Status,QualityCertainty.Unavailable),originals,interpreted,null));
                            }
                            for(int i=0;i<rules.Length;i++)
                            {
                                var rule=rules[i];
                                var operands=rule.Fields.Select(id=>row.Values.GetValueOrDefault(id)).ToArray();
                                if(rule.Kind==QualityKind.Unique)
                                {
                                    var unique=Key(row,rule.Fields,source,request.IgnoreCase,request.TrimIdentity);
                                    if(unique.Parts!=null) newMembers.Add((i+1,FeedCatalog.Pack(unique.Parts),
                                        FeedCatalog.Pack(Bounded(operands,true)),FeedCatalog.Pack(Bounded(operands,false))));
                                    else outcomes[i]=QualityRules.Unavailable(unique.Status??"MissingKey");
                                }
                                else outcomes[i]=QualityRules.Evaluate(rule,schema,source,row,request.Price!,coverage);
                                var outcome=outcomes[i];
                                if(outcome.Code==null || outcome.Certainty==QualityCertainty.Unavailable && !rule.ReportUnavailable || !Reserve()) continue;
                                bool unknown=rule.Fields.Any(id=>source.Fields[id]!=QualityFieldCoverage.Indexed);
                                newFindings.Add((i+1,outcome,
                                    FeedCatalog.Pack(Bounded(operands,true,unknown)),
                                    FeedCatalog.Pack(Bounded(operands,false,unknown)),
                                    outcome.Context==null?null:FeedCatalog.Pack(outcome.Context)));
                            }
                            long rowBytes=192+Size(identity)+Size(originals)+newMembers.Sum(x=>80+Size(x.Key)+Size(x.Originals)+Size(x.Interpreted))+
                                newFindings.Sum(x=>96+Size(x.Original)+Size(x.Interpreted)+Size(x.Context));
                            if(bytes+rowBytes>budget.PayloadBytes) {stop="Storage";return;}
                            long id=records+1;
                            bool affected=request.DuplicateAnalysis && key.Repeated || outcomes.Any(o=>o.Code!=null && o.Certainty!=QualityCertainty.Unavailable);
                            Insert(rec,id,f,row.Ordinal,row.Occurrence,identity,originals,affected);
                            foreach(var value in newMembers) Insert(member,value.Rule,value.Key,f,id,value.Originals,value.Interpreted);
                            foreach(var value in newFindings)
                                Insert(finding,value.Rule,f,id,(int)value.Outcome.Certainty,value.Outcome.Code,value.Original,value.Interpreted,value.Context);
                            for(int i=0;i<rules.Length;i++) staged[i].Record(outcomes[i],rules[i].ReportUnavailable);
                            after=row.Ordinal;
                            records++; findings+=newFindings.Count; bytes+=rowBytes;
                            if(request.DuplicateAnalysis && key.Status!=null) unusable++;
                            next=next with {Records=next.Records+1,MissingKey=next.MissingKey+(key.Status=="MissingKey"?1:0),
                                AmbiguousKey=next.AmbiguousKey+(key.Status=="AmbiguousKey"?1:0),
                                LimitedKey=next.LimitedKey+(key.Status is "LimitedKey" or "OmittedKey"?1:0),
                                OmittedKey=next.OmittedKey+(key.Status=="OmittedKey"?1:0),
                                RepeatedIdentifier=next.RepeatedIdentifier+(key.Repeated?1:0)};

                            bool Reserve()
                            {
                                if(findings+newFindings.Count<budget.Findings) return true;
                                capped=true;
                                return false;
                            }
                        }
                    });
                    recordCount=records; findingCount=findings; payload=bytes; inputLimit=stop;
                    findingCap=capped; identityUnavailable=unusable;
                    source=next with {Exhausted=read<budget.Batch && inputLimit==null};
                    for(int i=0;i<rules.Length;i++) counts[f,i].Add(staged[i]);
                    if(source.Exhausted) break;
                }
                catch(Exception error) when(ComparisonSession.Limit(error,input.Token,active.Token)!=null)
                {inputLimit=ComparisonSession.Limit(error,input.Token,active.Token);}
                catch(Exception) when(active.IsCancellationRequested) {RequireActive(cancellation);throw;}
                finally {temporary.ClearInterrupt();}
            }
            sources[f]=source;
        }

        RequireActive(cancellation);
        progress?.Report(ComparisonStage.Values);
        using var result=CancellationTokenSource.CreateLinkedTokenSource(active.Token);
        if(budget.ResultDuration==TimeSpan.Zero) result.Cancel();
        else result.CancelAfter(budget.ResultDuration??TimeSpan.FromSeconds(30));
        bool groupsComplete=false;
        Interrupt(result.Token,ComparisonStage.Values,budget);
        try
        {
            long uniqueFindings=temporary.Chunk(result.Token,()=>
            {
                Store.Exec("""
                    INSERT INTO groups(rule,k,feed,records,feeds)
                    SELECT rule,k,feed,count(*),1 FROM members GROUP BY rule,k,feed HAVING count(*)>1
                    ORDER BY rule,k,feed;
                    INSERT INTO groups(rule,k,feed,records,feeds)
                    SELECT rule,k,NULL,count(*),count(DISTINCT feed) FROM members WHERE rule=0
                        GROUP BY k HAVING count(DISTINCT feed)>1 ORDER BY k;
                    """);
                long needed=(long)Store.One("SELECT coalesce(sum(records),0) FROM groups WHERE rule>0")!;
                Store.Exec("""
                    INSERT INTO findings(rule,feed,record,certainty,code,original,interpreted,grp)
                    SELECT g.rule,m.feed,m.record,0,'NotUnique',m.originals,m.interpreted,g.id FROM groups g
                    JOIN members m ON m.rule=g.rule AND m.k=g.k AND m.feed=g.feed
                    WHERE g.rule>0 ORDER BY g.id,m.record LIMIT $p0
                    """,budget.Findings-findingCount);
                return findingCount+needed>budget.Findings?-1L:needed;
            });
            groupsComplete=true;
            if(uniqueFindings<0 || findingCap) resultLimit="Findings";
            using var pairs=Store.Command("SELECT rule,feed,sum(records) FROM groups WHERE rule>0 GROUP BY rule,feed");
            using var rows=pairs.ExecuteReader();
            while(rows.Read())
            {
                int f=rows.GetInt32(1), r=rows.GetInt32(0)-1;
                long n=rows.GetInt64(2);
                counts[f,r].Passed-=n;
                counts[f,r].Findings+=n;
            }
        }
        catch(Exception error) when(ComparisonSession.Limit(error,result.Token,active.Token)!=null)
        {resultLimit=ComparisonSession.Limit(error,result.Token,active.Token);}
        catch(Exception) when(active.IsCancellationRequested) {RequireActive(cancellation);throw;}
        finally {temporary.ClearInterrupt();}

        // A prefix proves a collision but cannot prove uniqueness.
        for(int f=0;f<sources.Length;f++)
        for(int r=0;r<rules.Length;r++)
        {
            ref var value=ref counts[f,r];
            value.LowerBound=!sources[f].Exhausted || rules[r].Kind==QualityKind.Unique && !groupsComplete;
            if(rules[r].Kind!=QualityKind.Unique || (sources[f].Exhausted && groupsComplete)) continue;
            long uncertain=value.Evaluated-value.Findings;
            value.Passed=0;value.Evaluated-=uncertain;value.Unavailable+=uncertain;
            if(!rules[r].ReportUnavailable) value.HiddenUnavailable+=uncertain;
        }
        RequireActive(cancellation);
        progress?.Report(ComparisonStage.Results);
        Interrupt(active.Token,ComparisonStage.Results,budget);
        try {Summarize(inputLimit,resultLimit,groupsComplete,identityUnavailable);}
        catch(Exception) when(active.IsCancellationRequested) {RequireActive(cancellation);throw;}
        finally {temporary.ClearInterrupt();}
        TemporaryBytes=temporary.Bytes;
        progress?.Report(inputLimit==null && resultLimit==null?ComparisonStage.Complete:ComparisonStage.Partial);
    }

    private void Summarize(string? inputLimit,string? resultLimit,bool groupsComplete,long identityUnavailable)
    {
        var totals=new Counts();
        var severities=new long[3];
        var identityCounts=new Counts {Unavailable=identityUnavailable,
            LowerBound=request.DuplicateAnalysis && (!groupsComplete || sources.Any(s=>!s.Exhausted))};
        using(var stored=Store.Command("SELECT feed,rule,certainty,count(*) FROM findings GROUP BY feed,rule,certainty"))
        using(var rows=stored.ExecuteReader())
        while(rows.Read())
        {
            int f=rows.GetInt32(0), r=rows.GetInt32(1)-1;
            ref var value=ref (r<0?ref identityCounts:ref counts[f,r]);
            if(rows.GetInt32(2)==(int)QualityCertainty.Unavailable) value.StoredUnavailable+=rows.GetInt64(3);
            else value.Stored+=rows.GetInt64(3);
        }
        for(int f=0;f<sources.Length;f++)
        {
            if(request.DuplicateAnalysis) identityCounts.Findings+=sources[f].RepeatedIdentifier;
            for(int r=0;r<rules.Length;r++)
            {
                var count=counts[f,r];
                totals.Add(count);
                severities[(int)rules[r].Severity]+=count.Findings;
            }
        }
        long affected=(long)Store.One("""
            SELECT count(*) FROM (
                SELECT id FROM records WHERE affected=1 UNION
                SELECT m.record FROM groups g JOIN members m ON m.rule=g.rule AND m.k=g.k AND m.feed=g.feed
            )
            """)!;
        long within=(long)Store.One("SELECT count(*) FROM groups WHERE feed IS NOT NULL AND rule "+(request.DuplicateAnalysis?"=0":">0"))!;
        long cross=(long)Store.One("SELECT count(*) FROM groups WHERE rule=0 AND feed IS NULL")!;
        totals.Add(identityCounts);
        Summary=new(sources.Length,sources.Count(s=>s.Exhausted || s.Records>0),sources.Sum(s=>s.Records),rules.Length,totals.Evaluated,
            severities[0],severities[1],severities[2]+identityCounts.Findings,totals.Conditional,totals.Unavailable,
            affected,within,cross,inputLimit,resultLimit,totals.Availability,totals.LowerBound);
    }

    private static (string[]? Parts,string? Status,bool Repeated) Key(ComparisonInput row,Guid[] identity,QualitySource source,bool ignoreCase,bool trim)
    {
        if(identity.Length==0) return (null,null,false);
        if(identity.Any(id=>source.Fields[id]!=QualityFieldCoverage.Indexed)) return (null,"UncoveredKey",false);
        if(identity.Any(id=>row.Values.GetValueOrDefault(id)?.HasOmissions(true)==true)) return (null,"OmittedKey",false);
        if(identity.Any(id=>row.Values.GetValueOrDefault(id)?.OriginalLimited==true)) return (null,"LimitedKey",false);
        var (parts,ambiguous)=ComparisonRules.Key(row,identity,ignoreCase,trim);
        return (parts?.Select(p=>p.Value).ToArray(),ambiguous?"AmbiguousKey":parts==null?"MissingKey":null,
            identity.Any(id=>row.Values.GetValueOrDefault(id)?.Original.GroupBy(x=>x,StringComparer.Ordinal).Any(g=>g.Count()>1)==true));
    }

    private static string Display(string[] parts)=>parts.Length==1?parts[0]:string.Join(" + ",parts.Select(p=>JsonSerializer.Serialize(p)));
    internal static Evidence Bounded(ComparisonValues?[] fields,bool raw,bool unknown=false,int limit=2048,int occurrences=24)
    {
        var coverage=unknown?QualityValueCoverage.Unknown:QualityValueCoverage.Complete;
        var omissions=fields.OfType<ComparisonValues>().SelectMany(f=>
            IndexedValueEvidence.Select(f.Omissions,raw).Concat(f.Parameters?.SelectMany(p=>IndexedValueEvidence.Select(p.Omissions,raw))??[])).ToArray();
        if(omissions.Length>0) coverage|=QualityValueCoverage.IndexOmission;
        foreach(var field in fields.OfType<ComparisonValues>())
        {
            var flags=raw?field.OriginalCoverage:field.InterpretedCoverage;
            if(flags==QualityValueCoverage.Complete && (raw?field.OriginalLimited:field.InterpretedLimited)) flags=QualityValueCoverage.Unknown;
            coverage|=flags;
        }
        var values=new List<string>();
        foreach(string value in fields.SelectMany(field=>QualityRules.Values(field,raw)))
        {
            if(values.Count>=occurrences || limit==0 && value.Length>0) {coverage|=QualityValueCoverage.Omitted;break;}
            int length=Math.Min(limit,value.Length);
            if(length<value.Length)
            {
                coverage|=QualityValueCoverage.Truncated;
                if(length>0 && char.IsHighSurrogate(value[length-1])) length--;
            }
            values.Add(value[..length]);
            if(value.Length==0) coverage|=QualityValueCoverage.Empty;
            limit-=Math.Min(limit,value.Length);
        }
        if(values.Count==0 && coverage==QualityValueCoverage.Complete) coverage=QualityValueCoverage.Missing;
        return new(values.ToArray(),coverage) {Omissions=omissions.Length==0?null:omissions};
    }
    private static int Size(string? text)=>text==null?0:Encoding.UTF8.GetByteCount(text);
    private static void Insert(SqliteCommand command,params object?[] args)
    {
        for(int i=0;i<args.Length;i++) command.Parameters[i].Value=args[i]??DBNull.Value;
        command.ExecuteNonQuery();
    }
    private void Interrupt(CancellationToken token,ComparisonStage stage,QualityBudget budget)=>
        temporary.Interrupt(token,budget.SqlStep==null?null:()=>budget.SqlStep(stage));
}
