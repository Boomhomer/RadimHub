using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

public sealed partial class QualitySession
{
    public QualityPage<QualityFinding> Findings(QualityQuery? query=null,long after=0,int size=40,CancellationToken cancellation=default)=>
        Read(cancellation,()=>
        {
            ValidatePage(after,size);
            query??=new();
            if(query.Identity?.Length>512) throw new ArgumentOutOfRangeException(nameof(query));
            var allowed=Enumerable.Range(0,rules.Length+1).Where(i=>
            {
                if(i==0) return (query.Rule==null || query.Rule==Guid.Empty) &&
                    (query.Severity==null || query.Severity==QualitySeverity.Information) &&
                    (query.Field==null || request.Identity.Contains(query.Field.Value));
                var rule=rules[i-1];
                return (query.Rule==null || query.Rule==rule.Id) && (query.Severity==null || query.Severity==rule.Severity) &&
                    (query.Field==null || rule.Fields.Contains(query.Field.Value));
            });
            string criteria="""
                WHERE ($p0 IS NULL OR h.feed=$p0) AND ($p1 IS NULL OR h.certainty=$p1)
                    AND h.rule IN (SELECT value FROM json_each($p2))
                    AND ($p3='' OR instr(r.identity,$p3)>0)
                """;
            object?[] args=[FeedIndex(query.Feed),(int?)query.Certainty,FeedCatalog.Pack(allowed),IdentityFilter(query.Identity)];
            long available=(long)Store.One($"SELECT count(*) FROM findings h JOIN records r ON r.id=h.record {criteria}",args)!;
            using var command=Store.Command($"""
                SELECT h.id,h.rule,h.certainty,h.code,h.original,h.interpreted,h.context,h.grp,
                    r.id,r.feed,r.ordinal,r.occurrence,r.identity,r.originals
                FROM findings h JOIN records r ON r.id=h.record
                {criteria} AND h.id>$p4 ORDER BY h.id LIMIT $p5
                """,[..args,after,size+1]);
            using var rows=command.ExecuteReader();
            var items=new List<QualityFinding>(size);
            while(rows.Read())
            {
                if(items.Count==size) return new QualityPage<QualityFinding>(items,items[^1].Cursor,available);
                int r=rows.GetInt32(1), f=rows.GetInt32(9);
                var rule=r==0?null:rules[r-1];
                var record=ReadRecord(rows,8);
                var original=ReadEvidence(rows,4);
                var interpreted=ReadEvidence(rows,5);
                var field=rule?.Fields[0]??request.Identity.FirstOrDefault();
                items.Add(new(rows.GetInt64(0),rule?.Id??Guid.Empty,rule?.Name??"Identita",rule?.Severity??QualitySeverity.Information,
                    (QualityCertainty)rows.GetInt32(2),sources[f].Feed,field,record,record.Identity,rows.GetString(3),
                    original.Values,interpreted.Values,rows.IsDBNull(7)?null:rows.GetInt64(7),Expected(rule),
                    rows.IsDBNull(6)?null:Strings(rows,6),rule?.Fields.ToArray()??request.Identity.ToArray(),
                    original.Coverage,interpreted.Coverage) {OriginalOmissions=original.Omissions,InterpretedOmissions=interpreted.Omissions});
            }
            return new QualityPage<QualityFinding>(items,null,available);
        });

    public QualityPage<QualityGroup> Groups(DuplicateKind kind,Guid? feed=null,string? identity=null,long after=0,
        int size=40,CancellationToken cancellation=default,Guid? rule=null)=>Read(cancellation,()=>
    {
        ValidatePage(after,size);
        if(identity?.Length>512 || !Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(identity));
        int selectedRule=rule is Guid id?Array.FindIndex(rules,x=>x.Id==id)+1:0;
        if(rule!=null && selectedRule==0) return new QualityPage<QualityGroup>([],null);
        using var command=Store.Command("""
            SELECT id,rule,k,feed,records,feeds FROM groups g WHERE id>$p0 AND rule=$p1
                AND (($p2=0 AND feed IS NOT NULL) OR ($p2=1 AND feed IS NULL))
                AND ($p3 IS NULL OR feed=$p3 OR feed IS NULL AND EXISTS
                    (SELECT 1 FROM members m WHERE m.rule=g.rule AND m.k=g.k AND m.feed=$p3))
                AND ($p4='' OR EXISTS (SELECT 1 FROM json_each(g.k) WHERE instr(value,$p4)>0))
            ORDER BY id LIMIT $p5
            """,after,selectedRule,
            (int)kind,FeedIndex(feed),IdentityFilter(identity),size+1);
        using var rows=command.ExecuteReader();
        var items=new List<QualityGroup>(size);
        while(rows.Read())
        {
            if(items.Count==size) return new QualityPage<QualityGroup>(items,items[^1].Cursor);
            int index=rows.GetInt32(1);
            int? source=rows.IsDBNull(3)?null:rows.GetInt32(3);
            Guid[] key=index==0?request.Identity:rules[index-1].Fields;
            bool complete=source is int f?Complete(sources[f]):sources.All(Complete);
            items.Add(new(rows.GetInt64(0),index==0?null:rules[index-1].Id,kind,Display(Strings(rows,2)),
                source is int s?sources[s].Feed:null,rows.GetInt64(4),rows.GetInt32(5),complete));

            bool Complete(QualitySource source)=>source.Exhausted && key.All(id=>source.Fields[id]==QualityFieldCoverage.Indexed) &&
                (index!=0?counts[Array.IndexOf(sources,source),index-1].Unavailable==0:
                    source.MissingKey==0 && source.AmbiguousKey==0 && source.LimitedKey==0);
        }
        return new QualityPage<QualityGroup>(items,null);
    });

    public QualityPage<QualityRecordMember> Members(long group,long after=0,int size=40,CancellationToken cancellation=default)=>
        Read(cancellation,()=>
        {
            ValidatePage(after,size);
            using var selected=Store.Command("SELECT rule,k,feed FROM groups WHERE id=$p0",group);
            using var selection=selected.ExecuteReader();
            if(!selection.Read()) return new QualityPage<QualityRecordMember>([],null);
            int rule=selection.GetInt32(0);
            string key=selection.GetString(1);
            int? feed=selection.IsDBNull(2)?null:selection.GetInt32(2);
            selection.Close();
            string access=feed!=null?"members m":"members m INDEXED BY members_by_record";
            string condition=feed!=null?"AND m.feed=$p4":"";
            using var command=Store.Command($"""
                SELECT r.id,r.feed,r.ordinal,r.occurrence,r.identity,r.originals,m.k,m.rule,m.originals
                FROM {access} JOIN records r ON r.id=m.record WHERE m.rule=$p0 AND m.k=$p1 AND m.record>$p2
                {condition} ORDER BY m.record LIMIT $p3
                """,feed!=null?[rule,key,after,size+1,feed]:[rule,key,after,size+1]);
            using var rows=command.ExecuteReader();
            var items=new List<QualityRecordMember>(size);
            while(rows.Read())
            {
                if(items.Count==size) return new QualityPage<QualityRecordMember>(items,items[^1].Cursor);
                var record=ReadRecord(rows,0);
                if(rows.GetInt32(7)!=0)
                {
                    var original=ReadEvidence(rows,8);
                    record=record with {Identity=Display(Strings(rows,6)),OriginalIdentifiers=original.Values,IdentifierCoverage=original.Coverage,
                        IdentifierOmissions=original.Omissions};
                }
                items.Add(new(rows.GetInt64(0),sources[rows.GetInt32(1)].Name,record));
            }
            return new QualityPage<QualityRecordMember>(items,null);
        });

    public IReadOnlyList<QualityAggregate> Aggregates(QualityDimension dimension)
    {
        var result=new Dictionary<(string Key,Guid? Field,string Name),Counts>();
        for(int f=0;f<sources.Length;f++)
        {
            var source=sources[f];
            for(int r=0;r<rules.Length;r++)
            {
                var rule=rules[r];
                var count=counts[f,r];
                switch(dimension)
                {
                    case QualityDimension.Feed: Add(source.Feed.ToString(),null,source.Name,count);break;
                    case QualityDimension.Rule: Add(rule.Id.ToString(),null,rule.Name,count);break;
                    case QualityDimension.Field:
                    case QualityDimension.Coverage:
                        foreach(var field in rule.Fields)
                        {
                            string state=source.Fields[field].ToString();
                            Add(dimension==QualityDimension.Field?field.ToString():state,field,schema[field].Name,count);
                        }
                        break;
                    case QualityDimension.Severity: Add(rule.Severity.ToString(),null,rule.Severity.ToString(),count);break;
                    default: throw new ArgumentOutOfRangeException(nameof(dimension));
                }
            }
        }
        return result.Select(x=>new QualityAggregate(dimension,x.Key.Key,x.Key.Field,x.Key.Name,x.Value.Evaluated,x.Value.Passed,
            x.Value.Findings,x.Value.Conditional,x.Value.Unavailable,x.Value.Availability,x.Value.LowerBound)).ToArray();

        void Add(string key,Guid? field,string name,Counts count)
        {
            var id=(key,field,name);
            var total=result.GetValueOrDefault(id);
            total.Add(count);
            result[id]=total;
        }
    }

    /// <summary>Borrow navigation to the exact pinned generation until the quality session is disposed.</summary>
    public IndexSearch RecordNavigation(CancellationToken cancellation=default)
    {
        RequireActive(cancellation);
        lease.Search.CheckComparisonLease(cancellation);
        return lease.Search;
    }

    private QualityRecord ReadRecord(SqliteDataReader row,int at)
    {
        var origin=sources[row.GetInt32(at+1)].Origin!;
        var original=ReadEvidence(row,at+5);
        return new(new(origin.Identity,row.GetInt64(at+2)),origin.Definition.RecordPath!,row.GetInt64(at+3),
            row.IsDBNull(at+4)?null:row.GetString(at+4),original.Values,original.Coverage) {IdentifierOmissions=original.Omissions};
    }

    private static Evidence ReadEvidence(SqliteDataReader row,int at)=>
        JsonSerializer.Deserialize<Evidence>(row.GetString(at))??throw new InvalidDataException("QualityEvidence");
    private static string[] Strings(SqliteDataReader row,int at)=>JsonSerializer.Deserialize<string[]>(row.GetString(at))??[];
    private static string? Expected(QualityRule? rule)
    {
        if(rule==null) return "Identity";
        return rule.Kind switch
        {
            QualityKind.Range=>FormattableString.Invariant($"{rule.Sign} · {rule.Min?.ToString(System.Globalization.CultureInfo.InvariantCulture)??"…"} – {rule.Max?.ToString(System.Globalization.CultureInfo.InvariantCulture)??"…"}"),
            QualityKind.Relation=>rule.Operator.ToString(),QualityKind.Format=>rule.Format.ToString(),
            QualityKind.MinLength or QualityKind.MaxLength=>rule.Length.ToString(),QualityKind.Allowed or QualityKind.Forbidden=>
                string.Join(", ",(rule.Values??[]).Take(8)),_=>rule.Kind.ToString()
        };
    }

    private int? FeedIndex(Guid? feed)=>feed==null?null:Array.FindIndex(sources,x=>x.Feed==feed);
    private string IdentityFilter(string? identity)=>(request.IgnoreCase?identity?.ToUpperInvariant():identity)??"";
    private static void ValidatePage(long after,int size)
    {
        if(after<0 || size is <1 or >PageLimit) throw new ArgumentOutOfRangeException(nameof(size));
    }

    private T Read<T>(CancellationToken cancellation,Func<T> action)
    {
        RequireActive(cancellation);
        using var read=CancellationTokenSource.CreateLinkedTokenSource(cancellation,closing.Token,lease.Expiration);
        read.CancelAfter(TimeSpan.FromSeconds(15));
        bool entered=false;
        try
        {
            gate.Wait(read.Token);
            entered=true;
            RequireActive(cancellation);
            lease.Search.CheckComparisonLease(read.Token);
            temporary.Interrupt(read.Token);
            var result=action();
            read.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch(Exception) when(read.IsCancellationRequested) {RequireActive(cancellation);throw new TimeoutException("QualityTime");}
        finally {if(entered) {temporary.ClearInterrupt();gate.Release();}}
    }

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
            try {await lease.Release().ConfigureAwait(false);}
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
