using System.Collections.ObjectModel;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed class HistoryTimeline : IAsyncDisposable
{
    public const int FeedLimit=4,PointLimit=32;
    private const int FallbackLimit=8192;
    private readonly AnalyticalPins? lease;
    private readonly object disposeGate=new();
    private Task? disposal;

    public IReadOnlyList<HistoryPoint> Points {get;}
    public IReadOnlyList<HistoryTimelineEvidence> Attempts {get;}
    public IReadOnlyList<HistorySeries> Series {get;}
    public IReadOnlyList<HistoryNumericRange> Ranges {get;}
    public bool Partial {get;}
    public bool LeaseExpired=>lease?.Expired==true;

    private HistoryTimeline(AnalyticalPins? lease,HistoryPoint[] points,HistoryTimelinePlan plan,
        HistorySeries[] series,HistoryNumericRange[] ranges,bool partial)
    {
        this.lease=lease;Points=Array.AsReadOnly(points);Attempts=Array.AsReadOnly(plan.Attempts);
        Series=Array.AsReadOnly(series);Ranges=Array.AsReadOnly(ranges);Partial=partial;
    }

    internal static HistoryTimeline Run(FeedCatalog catalog,HistoryTimelineRequest request,IProgress<ComparisonStage>? progress,CancellationToken cancellation)
    {
        progress?.Report(ComparisonStage.Scope);
        var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(x=>x.Id);
        var identity=request.Identity with {Fields=request.Identity.Fields.ToArray()};
        var target=request.Product.Select(p=>HistoryIdentityRules.Normalize(p,identity)).ToArray();
        var feeds=request.Feeds.ToArray();
        if(feeds.Length is <1 or >FeedLimit || feeds.Distinct().Count()!=feeds.Length || identity.Fields.Length is <1 or >ComparisonSession.IdentityLimit ||
            identity.Fields.Distinct().Count()!=identity.Fields.Length || target.Length!=identity.Fields.Length ||
            target.Any(v=>string.IsNullOrWhiteSpace(v) || v.Length>512 || v.Any(char.IsControl)) ||
            identity.Fields.Any(id=>schema.GetValueOrDefault(id)?.Type!=Interpretation.Text) || request.From>request.Through)
            throw new ArgumentException("HistoryTimeline");
        var options=HistoricalValues.Validate(request.Values,schema);
        request=request with {Feeds=feeds,Identity=identity,Product=target,Values=options};
        var plan=catalog.PlanTimeline(request,PointLimit/feeds.Length,cancellation);
        var selected=plan.Points.Select(x=>x.Generation).OfType<HistoryGeneration>().ToArray();
        var duration=TimeSpan.FromMinutes(3);
        AnalyticalPins? lease=null;
        if(selected.Length>0)
        {
            var (pinned,actual)=catalog.PinHistory(selected.Select(g=>(g.Index.Identity.FeedId,g.Id)).ToArray(),false,duration,cancellation);
            lease=new(pinned,duration,TimeSpan.FromSeconds(25));
            var current=actual.ToDictionary(g=>g.Id);
            plan=plan with {Points=plan.Points.Select(p=>p.Generation==null?p:p with {Generation=current[p.Generation.Id]}).ToArray()};
        }
        try {return Analyze(lease,plan,request,schema,progress,cancellation);}
        catch(Exception error)
        {
            try {lease?.Release().GetAwaiter().GetResult();}
            catch(Exception cleanup) {error.Data["AnalyticalCleanup"]=cleanup.GetType().Name;}
            throw;
        }
    }

    private static HistoryTimeline Analyze(AnalyticalPins? lease,HistoryTimelinePlan plan,HistoryTimelineRequest request,
        IReadOnlyDictionary<Guid,SemanticField> schema,IProgress<ComparisonStage>? progress,CancellationToken cancellation)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation,lease?.Expiration??default);
        deadline.CancelAfter(TimeSpan.FromSeconds(40));
        var token=deadline.Token;
        var points=new List<HistoryPoint>(plan.Points.Length);
        var ranges=new Dictionary<(Guid Feed,Guid Field,int Segment),HistoryNumericRange>();
        var fields=request.Identity.Fields.Concat(HistoricalValues.Projection(request.Values)).Distinct().ToArray();
        string packed=FeedCatalog.Pack(fields);
        bool partial=plan.LimitedFeeds.Length>0;
        int remaining=FallbackLimit;
        progress?.Report(ComparisonStage.Identities);
        foreach(var series in plan.Points.GroupBy(x=>x.Feed))
        {
            HistorySource? baseline=null;
            var last=new Dictionary<Guid,(string? Basis,string? Binding,bool Conditional,int Segment)>();
            int nextSegment=0;
            DateTimeOffset? previousDate=null;
            var failed=plan.Attempts.Where(a=>a.Feed==series.Key && a.Result is not UpdateState.Unchanged).ToArray();
            foreach(var item in series)
            {
                cancellation.ThrowIfCancellationRequested();
                if(lease?.Expired==true) throw new InvalidOperationException("SearchExpiredRepeatSearch");
                HistoryPresence presence=item.Deleted?HistoryPresence.Deleted:HistoryPresence.NoIndex;
                HistoryTimelineValue[] values=[];
                bool conditional=false;
                if(previousDate is {} before && failed.Any(a=>a.Time>before && a.Time<item.Acquired)) last.Clear();
                previousDate=item.Acquired;
                if(item.Generation is {} g && lease!=null)
                {
                    try
                    {
                        token.ThrowIfCancellationRequested();
                        var origin=lease.Search.Origin(g.Index.Identity,token);
                        var coverage=new ReadOnlyDictionary<Guid,QualityFieldCoverage>(fields.ToDictionary(id=>id,id=>AnalyticalFields.Coverage(origin,schema[id],schema)));
                        var source=new HistorySource(g,origin,coverage,origin.Definition.RecordPath!=null);
                        if(!source.Searchable || request.Identity.Fields.Any(id=>coverage[id]!=QualityFieldCoverage.Indexed))
                            presence=HistoryPresence.Incompatible;
                        else
                        {
                            baseline??=source;
                            var match=HistoryIdentityRules.Compatibility(baseline.Origin,origin,baseline.Fields,coverage,request.Identity.Fields);
                            conditional=match==HistoryIdentityCompatibility.Conditional;
                            bool usable=match==HistoryIdentityCompatibility.Compatible || conditional && request.Identity.AllowConditional;
                            if(!usable) presence=HistoryPresence.Incompatible;
                            else
                            {
                                var observation=Find(lease.Search,source,request,packed,ref remaining,token);
                                presence=observation.Presence;
                                if(conditional && presence==HistoryPresence.Absent) presence=HistoryPresence.Partial;
                                if(observation.Member is {} member)
                                {
                                    values=BuildValues(source,member,request.Values,schema,conditional);
                                    for(int i=0;i<values.Length;i++)
                                    {
                                        var v=values[i];var flag=conditional || v.Value.Cell.Conditional;
                                        if(v.Number is not decimal number) {last.Remove(v.Field);continue;}
                                        var binding=HistoryIdentityRules.Binding(source.Origin,v.Field);
                                        int segment=last.TryGetValue(v.Field,out var previous) && previous.Basis==v.Basis &&
                                            previous.Binding==binding && previous.Conditional==flag?previous.Segment:++nextSegment;
                                        last[v.Field]=(v.Basis,binding,flag,segment);
                                        values[i]=v with {Segment=segment};
                                        var key=(item.Feed,v.Field,segment);
                                        ranges[key]=ranges.TryGetValue(key,out var range)?
                                            range with {Minimum=Math.Min(range.Minimum,number),Maximum=Math.Max(range.Maximum,number),Latest=number,Acquired=item.Acquired}:
                                            new(item.Feed,v.Field,segment,v.Basis,number,number,number,item.Acquired,flag);
                                    }
                                }
                            }
                        }
                    }
                    catch(Exception error) when(!cancellation.IsCancellationRequested && !lease.Expired &&
                        (error is TimeoutException || token.IsCancellationRequested))
                    {presence=HistoryPresence.Partial;partial=true;}
                }
                if(presence!=HistoryPresence.Present) last.Clear();
                if(presence==HistoryPresence.Partial) partial=true;
                points.Add(new(item.Feed,item.Receipt,item.Sequence,item.Acquired,item.Generation,presence,conditional,item.Alternatives,values));
            }
        }
        cancellation.ThrowIfCancellationRequested();
        if(lease?.Expired==true) throw new InvalidOperationException("SearchExpiredRepeatSearch");
        progress?.Report(ComparisonStage.Results);
        var notes=request.Feeds.Select(feed=>Occurrences(feed,points.Where(p=>p.Feed==feed),plan.LimitedFeeds.Contains(feed))).ToArray();
        progress?.Report(partial?ComparisonStage.Partial:ComparisonStage.Complete);
        return new(lease,points.ToArray(),plan,notes,ranges.Values.ToArray(),partial);
    }

    private static (HistoryPresence Presence,HistoryValueMember? Member) Find(IndexSearch search,HistorySource source,HistoryTimelineRequest request,
        string fields,ref int remaining,CancellationToken token)
    {
        int matches=0;bool conflict=false,unusable=false;
        HistoryValueMember? member=null;
        var expected=request.Product;
        var identity=request.Identity;
        string path=source.Origin.Definition.RecordPath!;
        bool exact=!identity.IgnoreCase && !identity.Trim;
        if(exact)
        {
            var probe=search.ReadHistoryTarget(source.Generation,path,fields,identity,expected,Observe,token);
            if(matches>1 || conflict) return (HistoryPresence.Ambiguous,null);
            if(probe.Certified && !probe.Limited && !unusable)
                return matches==1?(HistoryPresence.Present,member):(HistoryPresence.Absent,null);
        }
        const int batch=256;
        int allowance=Math.Min(2048,remaining);
        if(source.Generation.Index.Records>allowance || allowance==0) return (HistoryPresence.Partial,null);
        (matches,conflict,unusable,member)=(0,false,false,null);
        long cursor=0,scanned=0;
        while(allowance>0)
        {
            token.ThrowIfCancellationRequested();
            int size=Math.Min(allowance,batch);
            int read=search.ReadComparison(source.Origin.Identity,path,fields,cursor,size,row=>{Observe(row);cursor=row.Ordinal;},token);
            scanned+=read;
            allowance-=read;remaining-=read;
            if(matches>1 || conflict) return (HistoryPresence.Ambiguous,null);
            if(read<size || scanned==source.Generation.Index.Records)
                return unusable?(HistoryPresence.Partial,null):matches==1?(HistoryPresence.Present,member):(HistoryPresence.Absent,null);
        }
        return (HistoryPresence.Partial,null);

        void Observe(ComparisonInput row)
        {
            var (parts,status,_)=HistoryIdentityRules.Read(row,identity,source.Fields);
            if(parts!=null)
            {
                if(!parts.Select(x=>x.Value).SequenceEqual(expected,StringComparer.Ordinal)) return;
                matches++;
                if(matches==1) member=new(row.Ordinal,row.Occurrence,row.Values);
                return;
            }
            unusable=true;
            if(status==HistoryKeyStatus.Ambiguous && identity.Fields.Select((id,i)=>
                row.Values.TryGetValue(id,out var values) && values.Original.Any(raw=>
                    HistoryIdentityRules.Normalize(raw,identity)==expected[i])).All(x=>x))
                conflict=true;
        }
    }

    private static HistoryTimelineValue[] BuildValues(HistorySource source,HistoryValueMember member,HistoryValueOptions options,
        IReadOnlyDictionary<Guid,SemanticField> schema,bool conditionalIdentity)
    {
        var compare=HistoricalValues.Context(options);
        var ready=HistoricalValues.Source(source with {Scanned=1,Exhausted=true},true);
        return options.Fields.Select(id=>
        {
            var field=schema[id];
            var score=ComparisonRules.Compare(field,compare,[ready],[1],[new([],member.Values)]);
            var side=HistoricalValues.Describe(score.Cells[0],field,options,source,ready,member);
            var cell=side.Cell;
            bool oneNumber=!options.Raw && field.Type==Interpretation.Number && cell is {State:ComparisonValueState.Unknown,Diagnostic:null,Values:[_]} &&
                (!ComparisonRules.IsPhysical(field) || cell.Unit!=null) && (field.Category!="price" || side.PriceBasis!=null);
            decimal? number=oneNumber && ComparisonRules.Parse(cell.Values[0],out decimal d)?d:null;
            string? basis=side.PriceBasis==null?cell.Unit??field.Unit:string.Join(" / ",side.PriceBasis);
            if(cell.State==ComparisonValueState.Unknown && cell.Diagnostic==null && cell.Values.Length>0)
                side=side with {Cell=cell with {State=ComparisonValueState.Equal,ComparisonConditional=conditionalIdentity || cell.Conditional}};
            return new HistoryTimelineValue(id,field.Name,side,number,basis,null);
        }).ToArray();
    }

    private static HistorySeries Occurrences(Guid feed,IEnumerable<HistoryPoint> points,bool limited)
    {
        DateTimeOffset? first=null,last=null,absence=null;
        var returns=new List<DateTimeOffset>();
        bool missing=false;
        foreach(var item in points)
        {
            if(item.Conditional) continue;
            if(item.Presence==HistoryPresence.Present)
            {
                first??=item.Acquired;last=item.Acquired;
                if(missing) {returns.Add(item.Acquired);missing=false;}
            }
            if(item.Presence==HistoryPresence.Absent && first!=null)
            {absence??=item.Acquired;missing=true;}
        }
        return new(feed,first,last,absence,returns,limited);
    }

    public IndexSearch RecordNavigation(CancellationToken cancellation=default)
    {
        lock(disposeGate)
        {
            if(disposal!=null || lease==null || LeaseExpired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
            lease.Search.CheckComparisonLease(cancellation);
            return lease.Search;
        }
    }

    public ValueTask DisposeAsync()
    {
        lock(disposeGate) return new(disposal??=lease?.Release()??Task.CompletedTask);
    }
}
