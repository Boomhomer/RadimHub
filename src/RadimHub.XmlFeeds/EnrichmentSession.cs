using System.Text;
using System.Text.Json;

namespace RadimHub.XmlFeeds;

public sealed partial class FeedCatalog
{
    public EnrichmentSession Enrich(EnrichmentInput input,EnrichmentPreset preset,IProgress<ComparisonStage>? progress=null,
        CancellationToken cancellation=default)=>EnrichmentSession.Run(this,input,preset,progress,cancellation);
}

public sealed class EnrichmentSession : IAsyncDisposable
{
    private static readonly TimeSpan Lease=TimeSpan.FromMinutes(3);
    private readonly AnalyticalPins pins;
    private readonly EnrichmentLookup lookup;
    private readonly AnalyticalStore temporary;
    private Session db=>temporary.Session;
    private readonly SemaphoreSlim gate=new(1),exports=new(1);
    private readonly CancellationTokenSource closing=new();
    private readonly object disposeGate=new();
    private Task? disposal;
    private readonly Dictionary<Guid,SemanticField> schema;
    private EnrichmentSummary? cachedSummary;
    public EnrichmentPreset Preset {get;}
    public string[] Headers {get;}
    public IReadOnlyList<SemanticField> OutputFields=>Preset.Fields.Select(f=>schema[f.Field]).ToArray();
    public IReadOnlyList<ComparisonSource> Sources=>lookup.Sources;
    public bool LeaseExpired=>pins.Expired;
    public long TemporaryBytes=>temporary.Bytes;
    public long CandidatesRead=>lookup.CandidatesRead;
    public long FallbackRecordsRead=>lookup.FallbackRecordsRead;
    public string? Limit {get;private set;}
    public long LookupMilliseconds {get;private set;}
    public long SelectionMilliseconds {get;private set;}
    public IndexSearch RecordNavigation(CancellationToken ct=default)
    {
        ct.ThrowIfCancellationRequested();
        closing.Token.ThrowIfCancellationRequested();
        if(pins.Expired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
        pins.Search.CheckComparisonLease(ct);
        return pins.Search;
    }

    private EnrichmentSession(AnalyticalPins pins,AnalyticalStore temporary,EnrichmentInput input,EnrichmentPreset preset,
        Dictionary<Guid,SemanticField> schema,ComparisonRequest request,EnrichmentBudget budget)
    {
        this.pins=pins;this.temporary=temporary;Preset=preset;Headers=input.Headers.ToArray();this.schema=schema;
        lookup=new(pins,temporary,request,schema,budget);
    }

    internal static EnrichmentSession Run(FeedCatalog catalog,EnrichmentInput input,EnrichmentPreset preset,IProgress<ComparisonStage>? progress,
        CancellationToken ct,EnrichmentBudget? budget=null)
    {
        var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Id);
        EnrichmentLimits.Validate(input,preset,schema);
        // Snapshot caller-owned arrays before admitting background work.
        preset=JsonSerializer.Deserialize<EnrichmentPreset>(FeedCatalog.Pack(preset))!;
        preset=preset with {Price=(preset.Price??new()) with {Currency=preset.Price?.Currency??schema.Values.FirstOrDefault(f=>!f.Archived && f.Key=="currency")?.Id}};
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var request=new ComparisonRequest(preset.Scope,preset.Keys.Select(k=>k.Field).ToArray(),preset.Fields.Select(f=>f.Field).ToArray(),
            IgnoreCase:preset.IgnoreCase,TrimIdentity:preset.Trim,AllowAssumedUnits:preset.AllowAssumedUnits,
            AllowHistoricalUnits:preset.AllowHistoricalUnits,Price:preset.Price);
        ComparisonSession.Validate(request,schema,EnrichmentLimits.Fields);
        string[] keys=input.Rows.Select(row=>KeyParts(row,preset)).Where(parts=>!parts.Any(string.IsNullOrWhiteSpace))
            .Select(FeedCatalog.Pack).Distinct(StringComparer.Ordinal).ToArray();
        progress?.Report(ComparisonStage.Scope);
        var pins=new AnalyticalPins(catalog.PinComparison(preset.Scope,Lease,ct),Lease,TimeSpan.FromSeconds(25));
        AnalyticalStore? temp=null;EnrichmentSession? session=null;
        try
        {
            temp=AnalyticalStore.Open(catalog.Root);session=new(pins,temp,input,preset,schema,request,budget??new());
            progress?.Report(ComparisonStage.Identities);
            session.lookup.Read(keys,ct);
            session.Limit=session.lookup.Limit;
            session.LookupMilliseconds=clock.ElapsedMilliseconds;
            progress?.Report(ComparisonStage.Values);
            clock.Restart();session.Materialize(input,ct);session.SelectionMilliseconds=clock.ElapsedMilliseconds;
            progress?.Report(session.Limit==null?ComparisonStage.Complete:ComparisonStage.Partial);
            return session;
        }
        catch {if(session!=null) session.DisposeAsync().AsTask().GetAwaiter().GetResult();
            else {try {pins.Release().GetAwaiter().GetResult();}finally {temp?.Dispose();}}throw;}
    }

    private void Materialize(EnrichmentInput input,CancellationToken ct)
    {
        db.Exec("""
            CREATE TABLE inputs(pos INTEGER PRIMARY KEY,k TEXT NOT NULL,data TEXT NOT NULL,status INTEGER NOT NULL DEFAULT 4,
                feeds INTEGER NOT NULL DEFAULT 0,records INTEGER NOT NULL DEFAULT 0,conflicts INTEGER NOT NULL DEFAULT 0,
                missing INTEGER NOT NULL DEFAULT 0,conditional INTEGER NOT NULL DEFAULT 0,manual INTEGER NOT NULL DEFAULT 0);
            CREATE INDEX enrichment_keys ON inputs(k,pos);
            CREATE TABLE resolved(k TEXT PRIMARY KEY,data TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE edits(pos INTEGER NOT NULL,field TEXT NOT NULL,data TEXT NOT NULL,PRIMARY KEY(pos,field)) WITHOUT ROWID;
            """);
        for(int start=0;start<input.Rows.Length;start+=256)
            temporary.Chunk(ct,()=>
            {
                using var insert=db.Command("INSERT INTO inputs(pos,k,data,missing) VALUES($p0,$p1,$p2,$p3)",0,"","",Preset.Fields.Length);insert.Prepare();
                for(int i=start;i<Math.Min(start+256,input.Rows.Length);i++)
                {
                    ct.ThrowIfCancellationRequested();var row=input.Rows[i];
                    insert.Parameters[0].Value=i+1;insert.Parameters[1].Value=Key(row);
                    insert.Parameters[2].Value=FeedCatalog.Pack(row);insert.ExecuteNonQuery();
                }
                return true;
            });
        string after="";long bytes=0;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromMinutes(3));
        while(true)
        {
            ct.ThrowIfCancellationRequested();
            if(deadline.IsCancellationRequested) {Limit??="SelectionTime";break;}
            var keys=db.Strings("SELECT DISTINCT k FROM inputs WHERE k>$p0 ORDER BY k LIMIT 64",after).ToArray();
            if(keys.Length==0) break;
            var projection=lookup.Project(keys,ct);
            foreach(var key in keys)
            {
                var row=Resolve(key,projection[key]);string packed=FeedCatalog.Pack(row);
                bytes+=Encoding.UTF8.GetByteCount(packed);
                if(bytes>96L<<20) {Limit??="SelectionStorage";return;}
                db.Exec("INSERT INTO resolved VALUES($p0,$p1)",key,packed);
                // Materialize filter counters per input, retaining original input columns and per-row semantics.
                using var read=db.Command("SELECT pos,data FROM inputs WHERE k=$p0",key);using var reader=read.ExecuteReader();
                var pending=new List<(long,string)>();while(reader.Read()) pending.Add((reader.GetInt64(0),reader.GetString(1)));
                foreach(var (position,data) in pending) Counters(Compose(position,Deserialize<string?[]>(data),row,[]));
            }
            after=keys[^1];
        }
    }

    private string Key(string?[] row)=>FeedCatalog.Pack(KeyParts(row,Preset));
    private static string[] KeyParts(string?[] row,EnrichmentPreset preset)=>preset.Keys.Select(k=>
    {
        string value=row[k.Column]??"";
        if(preset.Trim) value=value.Trim();
        return preset.IgnoreCase?value.ToUpperInvariant():value;
    }).ToArray();

    private EnrichmentRow Resolve(string key,EnrichmentProjection group)
    {
        var parts=Deserialize<string[]>(key);bool empty=parts.Any(string.IsNullOrWhiteSpace);
        var counts=group.Counts;var payloads=group.Payloads;
        var sources=Sources.Select((source,i)=>source with {Exhausted=group.Certified[i] && !group.Ambiguous[i]}).ToArray();
        bool ambiguity=counts.Any(n=>n>1) || group.Ambiguous.Any(x=>x);
        bool complete=sources.Length>0 && sources.All(s=>s.IdentityComplete);
        var status=empty?EnrichmentStatus.Empty:ambiguity?EnrichmentStatus.Ambiguous:counts.Sum()==0?
            complete?EnrichmentStatus.NotFound:EnrichmentStatus.Unverified:counts.Count(n=>n>0)>1?EnrichmentStatus.MultipleFeeds:EnrichmentStatus.Found;
        var fields=Preset.Fields.Select(spec=>
        {
            var field=schema[spec.Field];
            var request=new ComparisonRequest(Preset.Scope,Preset.Keys.Select(k=>k.Field).ToArray(),[spec.Field],Raw:spec.Raw,
                AllowAssumedUnits:Preset.AllowAssumedUnits,AllowHistoricalUnits:Preset.AllowHistoricalUnits,Price:Preset.Price??new(
                    Currency:schema.Values.FirstOrDefault(f=>f.Key=="currency" && !f.Archived)?.Id));
            var compared=ComparisonRules.Compare(field,request,sources,counts,payloads);
            var omissions=compared.Cells.SelectMany(c=>c.Omissions??[]).ToArray();
            bool conflict=ambiguity || compared.OutsideTolerance || compared.State is ComparisonValueState.Different or ComparisonValueState.Incomparable or ComparisonValueState.Ambiguous;
            bool parameters=compared.Parameters!=null;
            if(parameters && omissions.Length==0 && counts.Count(n=>n>0)>1 && compared.State!=ComparisonValueState.Equal) conflict=true;
            bool evidence=complete && !compared.ParametersLimited && !counts.Any(n=>n>1) && compared.Cells.All(c=>c.Diagnostic!="Limited" &&
                c.State is not (ComparisonValueState.Unindexed or ComparisonValueState.Incomparable or ComparisonValueState.Omitted));
            evidence&=omissions.Length==0;
            if(parameters)
                evidence&=!compared.Conditional && compared.Cells.All(c=>c.State!=ComparisonValueState.Unknown &&
                    (c.Parameters?.All(p=>p.Issues.Length==0)??true));
            var candidates=Enumerable.Range(0,sources.Length).Where(i=>counts[i]==1 && payloads[i]!=null && compared.Cells[i].Omissions==null &&
                (Usable(compared.Cells[i]) || parameters && compared.Cells[i].Parameters is { } items &&
                    items.Any(p=>p.Original.Length>0))).Select(i=>lookup.Candidate(spec.Field,spec.Raw,i,group.MemberIds[i],group.Ordinals[i],
                    group.Occurrences[i],payloads[i]!,compared.Cells[i])).ToArray();
            var strategy=spec.Strategy??Preset.Strategy;
            var priority=spec.Priority??Preset.Priority;
            if(Preset.Reference is Guid reference && spec.Priority==null) priority=[reference,..priority.Where(id=>id!=reference)];
            candidates=candidates.OrderBy(c=>{int index=Array.IndexOf(priority,c.Record.Identity.FeedId);return index<0?int.MaxValue:index;}).ToArray();
            EnrichmentCandidate? selected=null;
            bool unanimous=!conflict && evidence && candidates.Length>1 &&
                compared.Cells.Where(c=>c.Values.Length>0).All(c=>c.State==ComparisonValueState.Equal);
            if(!empty && !ambiguity && candidates.Length>0)
            {
                if(strategy==EnrichmentStrategy.SelectedSource) selected=candidates.FirstOrDefault(c=>
                    c.Record.Identity.FeedId==(priority.Length>0?priority[0]:Guid.Empty));
                else if(strategy==EnrichmentStrategy.Priority) selected=candidates.FirstOrDefault(c=>priority.Contains(c.Record.Identity.FeedId));
                else if(strategy==EnrichmentStrategy.NoConflict && !conflict && evidence) selected=candidates[0];
                else if(strategy==EnrichmentStrategy.Agreement && unanimous) selected=candidates[0];
            }
            string[] values=selected?.Cell.Values??[];
            EnrichmentCandidate[]? contributors=null;
            var allowedUnion=strategy switch
            {
                EnrichmentStrategy.Priority=>candidates.Where(c=>priority.Contains(c.Record.Identity.FeedId)).ToArray(),
                EnrichmentStrategy.NoConflict when !conflict=>candidates,
                EnrichmentStrategy.Agreement when unanimous=>candidates,
                _=>[]
            };
            if(spec.Union && field.Multiple && !empty && !ambiguity && evidence && allowedUnion.Length>1 &&
                allowedUnion.All(c=>(c.Coverage&(QualityValueCoverage.Unknown|QualityValueCoverage.Truncated|QualityValueCoverage.Omitted))==0))
            {
                // A union has multiple sources. Do not attribute the combined value to just one candidate.
                values=allowedUnion.SelectMany(c=>c.Cell.Values).ToArray();selected=null;
                contributors=allowedUnion;
            }
            if(spec.Deduplicate) values=values.Distinct(StringComparer.Ordinal).ToArray();
            return new EnrichmentCell(spec.Field,values,compared.State,conflict,selected?.Cell.Conditional??
                (compared.Conditional || contributors?.Any(c=>c.Cell.Conditional)==true),
                evidence,EnrichmentEdit.Automatic,selected,contributors!=null?"ExplicitUnion":strategy.ToString(),Contributors:contributors)
                {Omissions=omissions.Length==0?null:omissions};
        }).ToArray();
        var proof=sources.Select((source,i)=>new EnrichmentSourceEvidence(source.Feed,
            source.Origin==null?EnrichmentIdentityEvidence.Unavailable:!source.Searched?EnrichmentIdentityEvidence.Uncovered:
            counts[i]>1?EnrichmentIdentityEvidence.Duplicate:group.Ambiguous[i]?EnrichmentIdentityEvidence.Ambiguous:
            counts[i]==1?(group.Certified[i]?EnrichmentIdentityEvidence.Unique:EnrichmentIdentityEvidence.PresentUnverified):
            group.Certified[i]?EnrichmentIdentityEvidence.Absent:EnrichmentIdentityEvidence.Unverified,counts[i])).ToArray();
        return new(0,key,string.Join(" + ",parts),[],status,counts.Count(n=>n>0),counts.Sum(),fields,complete,proof);
    }

    private static bool Usable(ComparisonCell cell)=>cell.Values.Length>0 &&
        (cell.State is ComparisonValueState.Equal or ComparisonValueState.Different ||
            cell.State==ComparisonValueState.Unknown && cell.Diagnostic==null);

    private EnrichmentRow Compose(long pos,string?[] input,EnrichmentRow? row,EnrichmentCell[] edits)
    {
        row??=new(0,Key(input),string.Join(" + ",Preset.Keys.Select(k=>input[k.Column])),[],EnrichmentStatus.Unverified,0,0,
            Preset.Fields.Select(f=>new EnrichmentCell(f.Field,[],ComparisonValueState.Unknown,false,false,false,
                EnrichmentEdit.Automatic,null,"NotEvaluated")).ToArray(),false);
        var cells=row.Cells.Select(original=>
        {
            var cell=edits.FirstOrDefault(e=>e.Field==original.Field)??original;
            var spec=Preset.Fields.Single(f=>f.Field==cell.Field);string? source=spec.InputColumn is int at?input[at]:null;
            bool empty=source==null || source.Length==0 || Preset.EmptyMarkers?.Contains(source,StringComparer.Ordinal)==true;
            if(spec.InputMode==EnrichmentInputMode.FillEmpty && !empty && cell.Edit==EnrichmentEdit.Automatic)
                cell=cell with {Values=[source!],Selected=null,Contributors=null,Rule="PreservedInput",Complete=true,Conditional=false,Edit=EnrichmentEdit.Automatic};
            return cell with {Input=source};
        }).ToArray();
        return row with {Position=pos,Input=input,Cells=cells};
    }

    private void Counters(EnrichmentRow row)=>db.Exec("""
        UPDATE inputs SET status=$p1,feeds=$p2,records=$p3,conflicts=$p4,missing=$p5,conditional=$p6,manual=$p7 WHERE pos=$p0
        """,row.Position,(int)row.Status,row.Feeds,row.Records,row.Conflicts,row.Missing,row.Conditional,row.Manual);

    public EnrichmentPage Page(EnrichmentFilter filter=EnrichmentFilter.All,long after=0,int size=48,CancellationToken cancellation=default)=>Read(cancellation,()=>
    {
        if(size is <1 or >64) throw new ArgumentOutOfRangeException(nameof(size));
        string where=filter switch
        {
            EnrichmentFilter.All=>"1",EnrichmentFilter.Found=>"status IN (0,1)",EnrichmentFilter.NotFound=>"status=3",
            EnrichmentFilter.Unverified=>"status=4",EnrichmentFilter.Ambiguous=>"status=2",EnrichmentFilter.Conflicts=>"conflicts>0",
            EnrichmentFilter.Missing=>"missing>0",EnrichmentFilter.Conditional=>"conditional>0",EnrichmentFilter.Manual=>"manual=1",
            _=>throw new ArgumentOutOfRangeException(nameof(filter))
        };
        using var cmd=db.Command($"SELECT i.pos,i.data,r.data FROM inputs i LEFT JOIN resolved r ON r.k=i.k WHERE i.pos>$p0 AND {where} ORDER BY i.pos LIMIT $p1",after,size+1);
        using var reader=cmd.ExecuteReader();var rows=new List<EnrichmentRow>();
        while(reader.Read())
        {
            if(rows.Count==size) return new EnrichmentPage(rows.ToArray(),rows[^1].Position);
            long pos=reader.GetInt64(0);
            var edits=db.Strings("SELECT data FROM edits WHERE pos=$p0",pos).Select(Deserialize<EnrichmentCell>).ToArray();
            rows.Add(Compose(pos,Deserialize<string?[]>(reader.GetString(1)),reader.IsDBNull(2)?null:Deserialize<EnrichmentRow>(reader.GetString(2)),edits));
        }
        return new EnrichmentPage(rows.ToArray(),null);
    });

    public EnrichmentCandidate[] Candidates(string key,Guid field,long after=0,int size=40,CancellationToken cancellation=default)=>
        Read(cancellation,()=>ReadCandidates(key,field,after,size,cancellation));

    private EnrichmentCandidate[] ReadCandidates(string key,Guid field,long after,int size,CancellationToken cancellation)=>
        lookup.Candidates(key,field,Preset.Fields.Single(f=>f.Field==field).Raw,after,size,cancellation);

    public void Edit(long position,Guid field,long? candidate=null,string? entered=null,bool reset=false,CancellationToken cancellation=default)=>Read(cancellation,()=>
    {
        using var cmd=db.Command("SELECT i.data,r.data FROM inputs i LEFT JOIN resolved r ON r.k=i.k WHERE pos=$p0",position);
        using var reader=cmd.ExecuteReader();if(!reader.Read()) throw new KeyNotFoundException("EnrichmentRow");
        var input=Deserialize<string?[]>(reader.GetString(0));var row=Compose(position,input,reader.IsDBNull(1)?null:Deserialize<EnrichmentRow>(reader.GetString(1)),[]);
        var original=row.Cells.Single(c=>c.Field==field);
        if(reset) db.Exec("DELETE FROM edits WHERE pos=$p0 AND field=$p1",position,field.ToString());
        else
        {
            EnrichmentCell edit;
            if(candidate is long id)
            {
                if(id<1) throw new ArgumentOutOfRangeException(nameof(candidate));
                var chosen=ReadCandidates(row.Key,field,id-1,1,cancellation).SingleOrDefault(c=>c.Cursor==id)??throw new KeyNotFoundException("EnrichmentCandidate");
                bool manualParameter=chosen.Cell.Parameters is {Length:>0} && chosen.Cell.Values.Length>0;
                if(!chosen.CanSelect)
                    throw new InvalidOperationException("EnrichmentCandidateUnusable");
                edit=original with {Values=chosen.Cell.Values,Selected=chosen,Contributors=null,
                    Conditional=chosen.Cell.Conditional || manualParameter && chosen.Cell.Parameters!.Any(p=>p.Issues.Length!=0),
                    Complete=(chosen.Coverage&(QualityValueCoverage.Unknown|QualityValueCoverage.Truncated|QualityValueCoverage.Omitted))==0 &&
                        chosen.Cell.Diagnostic!="Limited",
                    Edit=EnrichmentEdit.Candidate,Rule="ManualCandidate"};
            }
            else
            {
                if(entered==null || entered.Length>EnrichmentLimits.ValueCharacters) throw new ArgumentException("EnrichmentManualValue");
                edit=original with {Values=[entered],Selected=null,Contributors=null,Edit=EnrichmentEdit.Entered,Rule="ManualEntry",Complete=true,Conditional=false};
            }
            db.Exec("INSERT INTO edits VALUES($p0,$p1,$p2) ON CONFLICT(pos,field) DO UPDATE SET data=excluded.data",position,field.ToString(),FeedCatalog.Pack(edit));
        }
        var edits=db.Strings("SELECT data FROM edits WHERE pos=$p0",position).Select(Deserialize<EnrichmentCell>).ToArray();
        Counters(Compose(position,input,row,edits));cachedSummary=null;return true;
    });

    public EnrichmentSummary Summary(CancellationToken cancellation=default)=>Read(cancellation,()=>
    {
        if(cachedSummary!=null)return cachedSummary;
        using var cmd=db.Command("SELECT count(*),count(DISTINCT CASE WHEN status<>5 THEN k END),sum(status IN (0,1)),sum(status=3),sum(status=4),sum(status=2),sum(conflicts),sum(missing),sum(manual) FROM inputs");
        using var r=cmd.ExecuteReader();r.Read();long N(int i)=>r.IsDBNull(i)?0:r.GetInt64(i);
        var counts=Enumerable.Range(0,9).Select(N).ToArray();
        var coverage=Preset.Fields.ToDictionary(f=>f.Field,_=>0L);long selected=0,manual=0;
        using var rows=db.Command("SELECT i.pos,i.data,r.data FROM inputs i LEFT JOIN resolved r ON r.k=i.k ORDER BY i.pos");
        using var data=rows.ExecuteReader();
        while(data.Read())
        {
            cancellation.ThrowIfCancellationRequested();long pos=data.GetInt64(0);
            var edits=db.Strings("SELECT data FROM edits WHERE pos=$p0",pos).Select(Deserialize<EnrichmentCell>).ToArray();
            var row=Compose(pos,Deserialize<string?[]>(data.GetString(1)),data.IsDBNull(2)?null:Deserialize<EnrichmentRow>(data.GetString(2)),edits);
            foreach(var c in row.Cells) {if(c.Values.Length>0) {selected++;coverage[c.Field]++;}if(c.Edit!=EnrichmentEdit.Automatic) manual++;}
        }
        return cachedSummary=new EnrichmentSummary(counts[0],counts[1],counts[2],counts[3],counts[4],counts[5],selected,counts[6],counts[7],manual,coverage,Limit);
    });

    public async Task<T> WithExport<T>(Func<CancellationToken,Task<T>> work,CancellationToken cancellation=default)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellation,closing.Token);
        await exports.WaitAsync(linked.Token).ConfigureAwait(false);
        try {return await work(linked.Token).ConfigureAwait(false);}finally {exports.Release();}
    }

    private T Read<T>(CancellationToken ct,Func<T> action)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(ct,closing.Token);gate.Wait(linked.Token);
        try {RecordNavigation(linked.Token);temporary.Interrupt(linked.Token);return action();}
        finally {temporary.ClearInterrupt();gate.Release();}
    }
    private static T Deserialize<T>(string text)=>JsonSerializer.Deserialize<T>(text)??throw new InvalidDataException("EnrichmentData");
    public ValueTask DisposeAsync() {lock(disposeGate) return new(disposal??=Release());}
    private async Task Release()
    {
        await closing.CancelAsync().ConfigureAwait(false);await exports.WaitAsync().ConfigureAwait(false);await gate.WaitAsync().ConfigureAwait(false);
        try {try {await pins.Release().ConfigureAwait(false);}finally {temporary.Dispose();}}
        finally {gate.Release();exports.Release();}
    }
}
