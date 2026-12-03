using System.Text;
using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum MatchMode { Exact, Prefix, Words, Phrase, WordPrefix, Substring }
public sealed record FeedScope(Guid[]? Feeds=null,Guid[]? Groups=null,bool All=false);
public sealed record ValueFilter(Guid[]? Fields=null,string[]? Categories=null,string[]? Paths=null,bool Interpreted=false);
public enum SearchEnd { More, Exhausted, Maximum }
public enum SearchOrder { Relevance, ValueId }
public sealed record SearchOptions(MatchMode Mode=MatchMode.Exact,bool CaseSensitive=true,int PageSize=50,
    int Maximum=10000,TimeSpan? Timeout=null,SearchOrder Order=SearchOrder.Relevance,int PageBytes=1<<20);
public sealed record SearchHit(GenerationIdentity Identity,long Ordinal,long ValueId,string Path,long Occurrence,
    string Value,Guid? Field,string? Category,bool ValueOmitted=false,bool PathOmitted=false);
public sealed record IndexedPath(int PathId,PathStatistics Statistics);
public sealed record RecordDetail(GenerationIdentity Identity,long Ordinal,string Path,long Occurrence,bool Limited,
    DetailEvent[] Events,IReadOnlyDictionary<int,NodePath> Paths);
public enum BulkDisposition { Found, NotFound, Unknown }
public sealed record BulkMatch(int Position,string Input,long Matches,int Feeds,bool MultipleInFeed,bool ScopeComplete=true,long UniqueRecords=0,bool RepeatedInRecord=false)
{
    public bool Evaluated { get; init; } = true;
    public long Occurrences=>Matches;
    public BulkDisposition Disposition=>Matches>0?BulkDisposition.Found:ScopeComplete?BulkDisposition.NotFound:BulkDisposition.Unknown;
}
public sealed record BulkResults(IReadOnlyList<BulkMatch> Items,IReadOnlyList<Guid> MissingIndexes,bool Complete,string? Diagnostic);

public sealed partial class FeedCatalog
{
    public IndexSearch OpenNavigation(FeedScope scope,TimeSpan? lifetime=null) =>
        OpenSession(scope,null,false,lifetime,navigation:true);

    public IndexSearch OpenSearch(FeedScope scope,ValueFilter? filter=null,bool requireTrigram=false,TimeSpan? lifetime=null) =>
        OpenSearch(scope,filter,requireTrigram,lifetime,default);

    public IndexSearch OpenSearch(FeedScope scope,ValueFilter? filter,bool requireTrigram,TimeSpan? lifetime,
        CancellationToken cancellation) =>
        OpenSession(scope,filter,requireTrigram,lifetime,navigation:false,cancellation:cancellation);

    private IndexSearch OpenSession(FeedScope scope,ValueFilter? filter,bool requireTrigram,TimeSpan? lifetime,bool navigation,
        int maximumFeeds=4096,CancellationToken cancellation=default)
    {
        filter??=new();
        var lease=lifetime??TimeSpan.FromMinutes(10);
        if (lease<TimeSpan.FromSeconds(1) || lease>TimeSpan.FromHours(24) ||
            scope.Feeds?.Length>4096 || scope.Groups?.Length>4096 || filter.Fields?.Length>64 ||
            filter.Categories?.Length>64 || filter.Paths?.Length>512 || filter.Paths?.Any(p=>p.Length>16384)==true ||
            filter.Categories?.Any(p=>p.Length>64)==true) throw new ArgumentOutOfRangeException(nameof(scope));
        filter=new(filter.Fields?.ToArray(),filter.Categories?.ToArray(),filter.Paths?.ToArray(),filter.Interpreted);
        var session=Guid.NewGuid().ToString();
        var (search,omitted)=Use(s=>{
            cancellation.ThrowIfCancellationRequested();
            s.Exec("DELETE FROM GenerationPins WHERE expires<=unixepoch()");
            var missing=new List<Guid>();
            var reports=new List<SearchCoverage>();
            var identities=new List<GenerationIdentity>();
            var omitted=new Dictionary<long,Guid[]>();
            long expires=DateTimeOffset.UtcNow.Add(lease).ToUnixTimeSeconds();
            using var query=s.Command("""
                SELECT f.id,d.g,d.definition,d.revision,d.id,d.acquisition,d.hash,overflow.details FROM Feeds f
                LEFT JOIN FeedGenerations d ON d.feed=f.id AND d.state='Active'
                LEFT JOIN GenerationValueOverflow overflow ON overflow.g=d.g
                WHERE $p0 OR f.id IN (SELECT value FROM json_each($p1)) OR f.id IN
                (SELECT feed FROM FeedGroupMembers WHERE grp IN (SELECT value FROM json_each($p2))) ORDER BY f.id LIMIT $p3
                """,scope.All,Pack(scope.Feeds??[]),Pack(scope.Groups??[]),maximumFeeds+1);
            using var reader=query.ExecuteReader();
            int count=0,pinned=0;
            while(reader.Read())
            {
                cancellation.ThrowIfCancellationRequested();
                if (++count>maximumFeeds) throw new InvalidOperationException("FeedScopeBudget");
                var feed=reader.GetGuid(0);
                if (reader.IsDBNull(1)) {missing.Add(feed);reports.Add(new(feed,null,SearchCoverageKind.NoIndex));continue;}
                var def=Decode<IndexDefinition>(reader.GetString(2));
                var revision=!reader.IsDBNull(3)?Revision(s,reader.GetGuid(3)):null;
                var plan=revision?.Plan;
                var identity=new GenerationIdentity(feed,reader.GetGuid(4),reader.IsDBNull(5)?null:reader.GetGuid(5),reader.GetString(6),revision?.RevisionId);
                if (!navigation)
                {
                    var bindings=plan==null?[]:SearchableBindings(plan,filter);
                    var coverage=def.Mode==IndexMode.Structural || requireTrigram && !def.Trigram
                        ? Coverage.None : AssessCoverage(def,plan,filter,bindings);
                    var reason=coverage switch
                    {
                        Coverage.Complete => SearchCoverageKind.Complete,
                        Coverage.Partial => SearchCoverageKind.PartialFields,
                        _ when def.Mode==IndexMode.Structural => SearchCoverageKind.StructureOnly,
                        _ when requireTrigram && !def.Trigram => SearchCoverageKind.NoTrigram,
                        _ when plan==null && (filter.Fields is {Length:>0} || filter.Categories is {Length:>0} || filter.Interpreted) => SearchCoverageKind.IncompatibleMode,
                        _ => SearchCoverageKind.MissingFieldOrPath
                    };
                    reports.Add(new(feed,identity,reason));
                    if(coverage!=Coverage.Complete) missing.Add(feed);
                    if(coverage==Coverage.None) continue;
                    if(!reader.IsDBNull(7))
                    {
                        var fields=Decode<ValueOverflowDiagnostic[]>(reader.GetString(7)).Select(value=>value.FieldId).ToHashSet();
                        var matching=bindings.Where(binding=>fields.Contains(binding.Field) &&
                            (def.Fields==null || def.Fields.Contains(binding.Owner))).Select(binding=>binding.Field).ToArray();
                        if(matching.Length>0) omitted.Add(reader.GetInt64(1),matching);
                    }
                }
                else reports.Add(new(feed,identity,SearchCoverageKind.Complete));
                s.Exec("INSERT INTO GenerationPins VALUES($p0,$p1,$p2)",session,reader.GetInt64(1),expires);
                identities.Add(identity);
                pinned++;
            }
            foreach(var explicitFeed in scope.Feeds?.Distinct()??Enumerable.Empty<Guid>())
                if (s.One("SELECT id FROM Feeds WHERE id=$p0",explicitFeed.ToString())==null) throw new KeyNotFoundException("FeedMissing");
            foreach(var group in scope.Groups?.Distinct()??Enumerable.Empty<Guid>())
                if (s.One("SELECT id FROM FeedGroups WHERE id=$p0",group.ToString())==null) throw new KeyNotFoundException("GroupMissing");
            cancellation.ThrowIfCancellationRequested();
            return (new IndexSearch(this,session,filter,requireTrigram,pinned,expires,missing.AsReadOnly(),identities.AsReadOnly(),navigation,
                reports.AsReadOnly(),filter.Interpreted && omitted.Count>0),omitted);
        });
        if(filter.Interpreted || omitted.Count==0) return search;

        // The pins are committed before scanning their bodies. Cancellation releases the pins on a failed open.
        try
        {
            search.CheckRawOmissions(omitted,cancellation);
            return search;
        }
        catch(Exception error)
        {
            try { search.Dispose(); }
            catch(SqliteException cleanup) { error.Data["PinCleanup"]=cleanup.SqliteErrorCode; }
            throw;
        }
    }

    private enum Coverage {None,Partial,Complete}
    private readonly record struct SearchBinding(Guid Field,Guid Owner,string? Category,string? Path);

    private static Coverage AssessCoverage(IndexDefinition definition,MappingPlan? plan,ValueFilter filter,SearchBinding[] matching)
    {
        if (plan==null)
        {
            if(filter.Fields is {Length:>0} || filter.Categories is {Length:>0} || filter.Interpreted) return Coverage.None;
            if(filter.Paths is not {Length:>0}) return Coverage.Complete;
            int covered=filter.Paths.Count(p=>SupportsPath(p,definition.Mode) &&
                (definition.Mode==IndexMode.Full || definition.Paths!.Contains(p)));
            return covered==0?Coverage.None:covered==filter.Paths.Length?Coverage.Complete:Coverage.Partial;
        }
        if (filter.Fields is not {Length:>0} && filter.Paths is not {Length:>0} && filter.Categories is not {Length:>0})
            return definition.Fields==null || plan.Fields.All(f=>definition.Fields.Contains(f.FieldId)) ? Coverage.Complete : Coverage.Partial;
        if(!matching.Any(f=>definition.Fields==null || definition.Fields.Contains(f.Owner))) return Coverage.None;
        bool complete=matching.All(f=>definition.Fields==null || definition.Fields.Contains(f.Owner)) &&
            (filter.Fields??[]).All(id=>matching.Any(f=>f.Owner==id)) &&
            (filter.Categories??[]).All(c=>matching.Any(f=>f.Category==c)) &&
            (filter.Paths??[]).All(p=>matching.Any(f=>f.Path==p));
        return complete?Coverage.Complete:Coverage.Partial;
    }

    private static SearchBinding[] SearchableBindings(MappingPlan plan,ValueFilter filter)
    {
        var owners=plan.Fields.Where(f=>
            (filter.Fields is not {Length:>0} || filter.Fields.Contains(f.FieldId)) &&
            (filter.Categories is not {Length:>0} || filter.Categories.Contains(f.Category))).ToArray();
        bool filterPaths=filter.Paths is {Length:>0};
        var fieldPaths=filterPaths && owners.Any(f=>f.Parameters==null)?MappingRules.FieldPaths(plan):null;
        var parameterPaths=filterPaths && owners.Any(f=>f.Parameters!=null)?MappingRules.ParameterPaths(plan):null;
        return owners.SelectMany(owner=>owner.Parameters is { } parameters
            ? parameters.Select(p=>new SearchBinding(p.Binding.FieldId,owner.FieldId,owner.Category,parameterPaths?[p.Binding.FieldId]))
            : new[]{new SearchBinding(owner.FieldId,owner.FieldId,owner.Category,fieldPaths?[owner.FieldId])})
            .Where(binding=>!filterPaths || binding.Path is string path && filter.Paths!.Contains(path)).ToArray();
    }

    private static bool SupportsPath(string canonical,IndexMode mode)
    {
        // Namespace URIs can contain '/'. Walk the length-prefixed expanded names.
        var rest=canonical.AsSpan();
        while (CanonicalXmlPath.TryReadSegment(ref rest,out var kind,out _,out _))
        {
            if (rest.IsEmpty) return kind is "Element" or "Attribute" ||
                mode==IndexMode.Selective && kind is "Text" or "Whitespace" or "CData";
            if (!kind.SequenceEqual("Element")) return false;
        }
        return false;
    }
}

public sealed partial class IndexSearch : IDisposable
{
    private readonly FeedCatalog catalog;
    private readonly string session;
    private readonly ValueFilter filter;
    internal bool SearchesInterpreted => filter.Interpreted;
    public bool HasOmissions { get; private set; }
    private readonly bool trigram;
    private readonly int count;
    private readonly object leaseGate=new();
    private long expires;
    private readonly bool navigation;
    public IReadOnlyList<GenerationIdentity> Generations {get;}
    public IReadOnlyList<Guid> MissingIndexes {get;}
    public IReadOnlyList<SearchCoverage> Coverage {get;}
    internal IndexSearch(FeedCatalog catalog,string session,ValueFilter filter,bool trigram,int count,long expires,IReadOnlyList<Guid> missing,
        IReadOnlyList<GenerationIdentity> identities,bool navigation,IReadOnlyList<SearchCoverage> coverage,bool hasOmissions=false)
    {
        this.catalog=catalog; this.session=session; this.filter=filter; this.trigram=trigram;
        HasOmissions=hasOmissions;
        this.count=count; this.expires=expires; MissingIndexes=missing; Generations=identities; this.navigation=navigation; Coverage=coverage;
    }

    internal void CheckRawOmissions(Dictionary<long,Guid[]> omitted,CancellationToken cancellation)
    {
        HasOmissions=Read(null,cancellation,(s,_)=>s.One("""
            WITH scoped AS MATERIALIZED (
                SELECT CAST(key AS INTEGER) AS g,value AS fields FROM json_each($p0)
            ), bindings AS MATERIALIZED (
                SELECT scope.g,field.value AS field FROM scoped scope CROSS JOIN json_each(scope.fields) field
            )
            SELECT 1 FROM scoped scope
            CROSS JOIN GenerationOrigins origin ON origin.g=scope.g
            CROSS JOIN IndexOmittedValues o ON o.g=origin.origin AND o.stage<>$p1
            CROSS JOIN bindings b ON b.g=scope.g AND b.field=o.field
            CROSS JOIN Records r INDEXED BY MembersByBody ON r.g=scope.g AND r.bodyG=o.g AND r.bodyOrdinal=o.ordinal
            LIMIT 1
            """,FeedCatalog.Pack(omitted),(int)OverflowStage.Join)!=null);
    }
    private void CheckLease(Session s)
    {
        long deadline=Interlocked.Read(ref expires);
        if (deadline==0 || (count==0 ? DateTimeOffset.UtcNow.ToUnixTimeSeconds()>=deadline :
            !Equals(s.One("SELECT count(*) FROM GenerationPins WHERE session=$p0 AND expires>unixepoch()",session),(long)count)))
            throw new InvalidOperationException("SearchExpiredRepeatSearch");
    }
    public bool LeaseExpired => DateTimeOffset.UtcNow.ToUnixTimeSeconds()>=Interlocked.Read(ref expires);

    public void Renew(TimeSpan lifetime) => RenewCore(lifetime,null,default);

    /// <summary>Attempts a bounded renewal. Busy or locked databases can be retried while the lease is valid.</summary>
    public bool TryRenew(TimeSpan lifetime,CancellationToken cancellation=default)
    {
        try { RenewCore(lifetime,1,cancellation); return true; }
        catch(SqliteException error) when(error.SqliteErrorCode is 5 or 6) { return false; }
    }

    private void RenewCore(TimeSpan lifetime,int? timeout,CancellationToken cancellation)
    {
        if (lifetime<TimeSpan.FromSeconds(1) || lifetime>TimeSpan.FromHours(24)) throw new ArgumentOutOfRangeException(nameof(lifetime));
        lock(leaseGate)
        {
            cancellation.ThrowIfCancellationRequested();
            if(LeaseExpired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
            using var s=catalog.OpenIndexSession(timeout);
            s.Tx=s.Db.BeginTransaction(deferred:false);
            cancellation.ThrowIfCancellationRequested();
            CheckLease(s);
            if(LeaseExpired) throw new InvalidOperationException("SearchExpiredRepeatSearch");
            var expiry=DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
            using var change=s.Command("UPDATE GenerationPins SET expires=$p1 WHERE session=$p0 AND expires>unixepoch()",session,expiry);
            if(change.ExecuteNonQuery()!=count) throw new InvalidOperationException("SearchExpiredRepeatSearch");
            cancellation.ThrowIfCancellationRequested();
            s.Tx.Commit();
            Interlocked.Exchange(ref expires,expiry);
        }
    }
    public void Dispose()
    {
        lock(leaseGate) Release();
    }

    private void Release()
    {
        if (Interlocked.Read(ref expires)==0) return;
        for(int retry=0;;retry++)
        {
            try
            {
                catalog.Use(s=>{s.Exec("DELETE FROM GenerationPins WHERE session=$p0",session);return true;});
                Interlocked.Exchange(ref expires,0);
                return;
            }
            catch(SqliteException ex) when(ex.SqliteErrorCode==10 && retry<3)
            {
                // Windows may still be closing shared-memory handles after a killed writer.
                Thread.Sleep(50*(retry+1));
            }
        }
    }
    private T Read<T>(TimeSpan? timeout,CancellationToken cancellation,Func<Session,CancellationToken,T> action)
    {
        TimeSpan budget=timeout??TimeSpan.FromSeconds(15);
        if (budget<=TimeSpan.Zero || budget>TimeSpan.FromMinutes(5)) throw new ArgumentOutOfRangeException(nameof(timeout));
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(budget);
        var ct=deadline.Token;
        ct.ThrowIfCancellationRequested();
        using var s=catalog.OpenIndexSession();
        s.Db.DefaultTimeout=1;
        s.Exec("PRAGMA temp_store=MEMORY");
        SQLitePCL.raw.sqlite3_progress_handler(s.Db.Handle,1000,_=>ct.IsCancellationRequested?1:0,null);
        try
        {
            s.Tx=s.Db.BeginTransaction(deferred:true);
            CheckLease(s);
            var result=action(s,ct);
            ct.ThrowIfCancellationRequested();
            return result;
        }
        catch (Exception) when(ct.IsCancellationRequested)
        {
            cancellation.ThrowIfCancellationRequested();
            throw new TimeoutException("SearchTimeout");
        }
        finally { SQLitePCL.raw.sqlite3_progress_handler(s.Db.Handle,0,null,null); }
    }
    private string Filters(SqliteCommand command)
    {
        var sql=new StringBuilder(" AND v.interpreted=$interpreted");
        command.Parameters.AddWithValue("$interpreted",filter.Interpreted);
        void Include<T>(string column,string parameter,T[]? values)
        {
            if (values is not {Length:>0}) return;
            sql.Append($" AND {column} IN (SELECT value FROM json_each({parameter}))");
            command.Parameters.AddWithValue(parameter,FeedCatalog.Pack(values));
        }
        Include("v.field","$fields",filter.Fields);
        Include("v.category","$categories",filter.Categories);
        Include("p.canonical","$paths",filter.Paths);
        return sql.ToString();
    }
    public SearchPages Query(string text,SearchOptions? options=null)
    {
        if (navigation) throw new InvalidOperationException("NavigationSession");
        options??=new();
        if (text==null || options.Mode!=MatchMode.Exact && string.IsNullOrWhiteSpace(text) || text.Length>2048 || text.Contains('\0') || !Enum.IsDefined(options.Mode) || !Enum.IsDefined(options.Order) ||
            options.PageBytes is <1024 or >(16<<20) || options.PageSize is <1 or >1000 || options.Maximum is <1 or >1_000_000)
            throw new ArgumentOutOfRangeException(nameof(text));
        if (options.Mode==MatchMode.Substring && (!trigram || text.EnumerateRunes().Take(3).Count()<3))
            throw new ArgumentException("SubstringRequiresTrigramAndThreeCharacters");
        if (options.CaseSensitive && options.Mode is MatchMode.Words or MatchMode.Phrase or MatchMode.WordPrefix)
            throw new ArgumentException("UnicodeFullTextIsCaseInsensitive");
        return new(this,text,options);
    }
    private static string Quote(string text)=>"\""+text.Replace("\"","\"\"")+"\"";
    private static string? PrefixEnd(string text)
    {
        var runes=text.EnumerateRunes().ToArray();
        for(int i=runes.Length-1;i>=0;i--)
        {
            int next=runes[i].Value+1;
            if (next==0xd800) next=0xe000;
            if (next<=0x10ffff) return string.Concat(runes.Take(i))+new Rune(next);
        }
        return null;
    }

    public sealed class SearchPages
    {
        private readonly IndexSearch search;
        private readonly string text;
        private readonly SearchOptions options;
        private long id,rank=-1,lastGeneration,lastOrdinal;
        private int returned;
        public SearchEnd End {get;private set;}
        public bool IsComplete=>End!=SearchEnd.More;
        internal SearchPages(IndexSearch search,string text,SearchOptions options)=>(this.search,this.text,this.options)=(search,text,options);
        public SearchPages Fork() => new(search,text,options)
        {
            id=id,rank=rank,lastGeneration=lastGeneration,lastOrdinal=lastOrdinal,returned=returned,End=End
        };
        public IReadOnlyList<SearchHit> Next(CancellationToken cancellation=default)
        {
            int take=Math.Min(options.PageSize,options.Maximum-returned);
            if (IsComplete) return [];
            var result=search.Read(options.Timeout,cancellation,(s,ct)=>{
                using var c=s.Command("");
                string column=options.CaseSensitive?"v.text":"v.folded";
                string needle=options.CaseSensitive?text:FeedIndex.Fold(text);
                c.Parameters.AddWithValue("$q",needle);
                string join="",condition,score="0";
                if (options.Mode==MatchMode.Exact) condition=column+"=$q";
                else if (options.Mode==MatchMode.Prefix)
                {
                    condition=column+">=$q";
                    if (PrefixEnd(needle) is {} end)
                    {
                        condition+=" AND "+column+"<$upper";
                        c.Parameters.AddWithValue("$upper",end);
                    }
                }
                else
                {
                    bool sub=options.Mode==MatchMode.Substring;
                    string table=sub?"ValueTrigram":"ValueFTS";
                    join=$" JOIN {table} ON {table}.rowid=v.id ";
                    condition=table+" MATCH $match";
                    var terms=needle.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
                    string expression=options.Mode switch {
                        MatchMode.Phrase or MatchMode.Substring=>Quote(FeedIndex.Fold(needle)),
                        MatchMode.WordPrefix=>string.Join(" AND ",terms.Select(t=>Quote(t)+"*")),
                        _=>string.Join(" AND ",terms.Select(Quote))};
                    c.Parameters.AddWithValue("$match",expression);
                    if(sub) condition+=" AND instr("+column+",$q)>0";
                    // Corpus-independent relevance keeps a pinned cursor stable during unrelated writes.
                    if (options.Order==SearchOrder.Relevance) score="CASE WHEN v.folded=$q THEN 0 WHEN instr(v.folded,$q)=1 THEN 1 WHEN instr(v.folded,$q)>0 THEN 2 ELSE 3 END";
                }
                string valueJoin=options.Mode is MatchMode.Exact or MatchMode.Prefix?"CROSS JOIN":"JOIN";
                string generationOrder=options.Order==SearchOrder.ValueId?"0":"d.g";
                string recordOrder=options.Order==SearchOrder.ValueId?"0":"r.ordinal";
                c.CommandText=$"""
                    SELECT d.feed,d.id,d.acquisition,d.hash,d.revision,r.ordinal,v.id,length(CAST(p.canonical AS BLOB)),r.occurrence,
                        length(CAST(v.text AS BLOB)),v.field,v.category,{score} AS relevance,{generationOrder} AS genSort,{recordOrder} AS ordSort
                    FROM GenerationPins pin JOIN FeedGenerations d ON d.g=pin.g
                    JOIN GenerationOrigins o ON o.g=d.g {valueJoin} IndexedValues v ON v.g=o.origin {join}
                    JOIN StructurePaths p ON p.g=v.g AND p.path=v.path CROSS JOIN Records r ON r.g=d.g AND r.bodyG=v.g AND r.bodyOrdinal=v.ordinal
                    WHERE pin.session=$session AND {condition} {search.Filters(c)}
                    AND ({score},{generationOrder},{recordOrder},v.id)>($rank,$gen,$ord,$last) ORDER BY relevance,genSort,ordSort,v.id LIMIT $take
                    """;
                c.Parameters.AddWithValue("$session",search.session);
                c.Parameters.AddWithValue("$rank",rank);
                c.Parameters.AddWithValue("$gen",lastGeneration);
                c.Parameters.AddWithValue("$ord",lastOrdinal);
                c.Parameters.AddWithValue("$last",id);
                c.Parameters.AddWithValue("$take",take+1);
                using var r=c.ExecuteReader();
                var hits=new List<SearchHit>();
                long lastRank=rank,gen=lastGeneration,ord=lastOrdinal;
                long remaining=options.PageBytes;
                bool more=false;
                using var payload=s.Command("SELECT p.canonical,v.text FROM IndexedValues v JOIN StructurePaths p ON p.g=v.g AND p.path=v.path WHERE v.id=$p0",0);
                while(r.Read())
                {
                    ct.ThrowIfCancellationRequested();
                    if(hits.Count==take) {more=true;break;}
                    long pathBytes=2*r.GetInt64(7),valueBytes=2*r.GetInt64(9);
                    string? category=r.IsDBNull(11)?null:r.GetString(11);
                    long fixedBytes=512+2*(category?.Length??0);
                    if (fixedBytes+pathBytes+valueBytes>remaining && hits.Count>0) {more=true;break;}
                    remaining-=fixedBytes;
                    bool omitPath=pathBytes>remaining;
                    if (!omitPath) remaining-=pathBytes;
                    bool omitValue=valueBytes>remaining;
                    if (!omitValue) remaining-=valueBytes;
                    string path="",value="";
                    if (!omitPath || !omitValue)
                    {
                        payload.Parameters[0].Value=r.GetInt64(6);
                        using var data=payload.ExecuteReader();
                        if(!data.Read()) throw new InvalidDataException("IndexIntegrity");
                        if(!omitPath) path=data.GetString(0);
                        if(!omitValue) value=data.GetString(1);
                    }
                    hits.Add(new(Identity(r),r.GetInt64(5),r.GetInt64(6),path,r.GetInt64(8),value,
                        r.IsDBNull(10)?null:r.GetGuid(10),category,omitValue,omitPath));
                    lastRank=r.GetInt64(12);gen=r.GetInt64(13);ord=r.GetInt64(14);
                }
                return (hits,lastRank,gen,ord,more);
            });
            if (result.hits.Count>0) { id=result.hits[^1].ValueId; rank=result.lastRank;lastGeneration=result.gen;lastOrdinal=result.ord; }
            returned+=result.hits.Count;
            End=!result.more?SearchEnd.Exhausted:returned==options.Maximum?SearchEnd.Maximum:SearchEnd.More;
            return result.hits;
        }
    }

    private static GenerationIdentity Identity(SqliteDataReader r)=>new(r.GetGuid(0),r.GetGuid(1),
        r.IsDBNull(2)?null:r.GetGuid(2),r.GetString(3),r.IsDBNull(4)?null:r.GetGuid(4));

    public string ReadValue(GenerationIdentity identity,long ordinal,long valueId,CancellationToken cancellation=default)=>
        Read(null,cancellation,(s,ct)=>s.One("""
            SELECT v.text FROM GenerationPins pin JOIN FeedGenerations d ON d.g=pin.g JOIN Records r ON r.g=d.g JOIN IndexedValues v ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal
            WHERE pin.session=$p0 AND d.id=$p1 AND d.feed=$p2 AND d.hash=$p3 AND d.acquisition IS $p4 AND d.revision IS $p5
              AND r.ordinal=$p6 AND v.id=$p7
            """,session,identity.GenerationId.ToString(),identity.FeedId.ToString(),identity.Hash,identity.AcquisitionId?.ToString(),
            identity.RevisionId?.ToString(),ordinal,valueId) as string??throw new KeyNotFoundException("ValueMissingRepeatSearch"));

    public IReadOnlyList<IndexedPath> Structure(Guid generation,int afterPath=0,int limit=100,CancellationToken cancellation=default,int pageBytes=4<<20)
    {
        if (pageBytes is <1024 or >(16<<20) || limit is <1 or >512) throw new ArgumentOutOfRangeException(nameof(limit));
        return Read(null,cancellation,(s,ct)=>{
            using var c=s.Command("""
            SELECT p.path,p.stats,length(CAST(p.stats AS BLOB)) FROM StructurePaths p JOIN FeedGenerations d ON d.g=p.g JOIN GenerationPins pin ON pin.g=d.g
            WHERE pin.session=$p0 AND d.id=$p1 AND p.path>$p2 ORDER BY p.path LIMIT $p3
            """,session,generation.ToString(),afterPath,limit);
            using var r=c.ExecuteReader();
            var rows=new List<IndexedPath>();
            long remaining=pageBytes;
            while(r.Read())
            {
                ct.ThrowIfCancellationRequested();
                long charge=256+2*r.GetInt64(2);
                if(charge>remaining)
                {
                    if(rows.Count==0) throw new InvalidOperationException("StructurePageBudget");
                    break;
                }
                rows.Add(new(r.GetInt32(0),System.Text.Json.JsonSerializer.Deserialize<PathStatistics>(r.GetString(1))!));
                remaining-=charge;
            }
            return rows;
        });
    }

    public RecordDetail OpenNode(GenerationIdentity identity,string path,long occurrence,CancellationToken cancellation=default,int detailBytes=4<<20)
    {
        var ordinal=Read(null,cancellation,(s,ct)=>s.One("""
            SELECT r.ordinal FROM FeedGenerations d JOIN GenerationPins pin ON pin.g=d.g
            JOIN StructurePaths p ON p.g=d.g JOIN Records r ON r.g=d.g AND r.path=p.path
            WHERE pin.session=$p0 AND d.id=$p1 AND p.canonical=$p2 AND r.occurrence=$p3
            """,session,identity.GenerationId.ToString(),path,occurrence));
        if (ordinal is not long n) throw new KeyNotFoundException("NodeMissing");
        return OpenDetail(identity,n,cancellation,detailBytes);
    }

    public RecordDetail OpenDetail(GenerationIdentity identity,long ordinal,CancellationToken cancellation=default,int detailBytes=4<<20)=>
        Read(null,cancellation,(s,ct)=>{
            if(detailBytes is <1024 or >(64<<20)) throw new ArgumentOutOfRangeException(nameof(detailBytes));
            using var c=s.Command("""
                SELECT d.feed,d.id,d.acquisition,d.hash,d.revision,p.canonical,r.occurrence,coalesce(r.detailOverride,b.detail),b.limited,r.g,
                    length(coalesce(r.detailOverride,b.detail)),length(CAST(p.canonical AS BLOB))
                FROM FeedGenerations d JOIN GenerationPins pin ON pin.g=d.g JOIN Records r ON r.g=d.g
                JOIN IndexBodies b ON b.g=r.bodyG AND b.ordinal=r.bodyOrdinal JOIN StructurePaths p ON p.g=r.g AND p.path=r.path
                WHERE pin.session=$p0 AND d.id=$p1 AND r.ordinal=$p2
                """,session,identity.GenerationId.ToString(),ordinal);
            using var r=c.ExecuteReader();
            if (!r.Read() || Identity(r)!=identity) throw new KeyNotFoundException("DetailMissingRepeatSearch");
            long remaining=detailBytes-512-4*r.GetInt64(10)-2*r.GetInt64(11);
            if(remaining<0) throw new InvalidOperationException("DetailByteBudget");
            var events=MappingWire.Decode<DetailEvent[]>((byte[])r[7]);
            using var paths=s.Command("""
                SELECT path,stats,length(CAST(stats AS BLOB)) FROM StructurePaths WHERE g=$p0 AND path IN (SELECT value FROM json_each($p1))
                """,r.GetInt64(9),FeedCatalog.Pack(events.Select(e=>e.Path).Distinct()));
            using var pr=paths.ExecuteReader();
            var names=new Dictionary<int,NodePath>();
            while(pr.Read())
            {
                remaining-=256+2*pr.GetInt64(2);
                if(remaining<0) throw new InvalidOperationException("DetailByteBudget");
                names.Add(pr.GetInt32(0),System.Text.Json.JsonSerializer.Deserialize<PathStatistics>(pr.GetString(1))!.Path);
            }
            return new RecordDetail(identity,ordinal,r.GetString(5),r.GetInt64(6),r.GetBoolean(8),events,names);
        });

    internal SqliteCommand BulkCommand(Session s,bool caseSensitive)
    {
        var c=s.Command("");
        string column=caseSensitive?"text":"folded";
        string index=caseSensitive?"ValueExact":"ValueFolded";
        c.CommandText=$"""
            WITH perfeed AS MATERIALIZED (
              SELECT w.key AS pos,(SELECT json_array(count(*),count(DISTINCT r.ordinal)) FROM GenerationOrigins o CROSS JOIN IndexedValues v INDEXED BY {index} ON v.g=o.origin
                CROSS JOIN Records r ON r.g=o.g AND r.bodyG=v.g AND r.bodyOrdinal=v.ordinal
                JOIN StructurePaths p ON p.g=v.g AND p.path=v.path
                WHERE o.g=pin.g AND v.{column}=w.value {Filters(c)}) AS n
              FROM json_each($inputs) w LEFT JOIN GenerationPins pin ON pin.session=$session)
            SELECT pos,sum(n->>0),sum((n->>1)>0),max(n->>1),sum(n->>1),max((n->>0)>(n->>1))
            FROM perfeed GROUP BY pos ORDER BY pos
            """;
        c.Parameters.Add("$inputs",SqliteType.Text);
        c.Parameters.AddWithValue("$session",session);
        return c;
    }

    public BulkResults Bulk(IReadOnlyList<string> inputs,bool caseSensitive=true,TimeSpan? timeout=null,CancellationToken cancellation=default)
    {
        if (navigation) throw new InvalidOperationException("NavigationSession");
        if (inputs.Count>10000 || inputs.Any(t=>t==null || t.Length>2048) || inputs.Sum(t=>(long)t.Length)>4_000_000)
            throw new ArgumentOutOfRangeException(nameof(inputs));
        var items=new List<BulkMatch>(inputs.Count);
        bool complete=MissingIndexes.Count==0 && !HasOmissions;
        try
        {
            Read(timeout,cancellation,(s,ct)=>{
                using var c=BulkCommand(s,caseSensitive);
                var inputTable=c.Parameters["$inputs"];
                // Bound intermediate aggregates even when every scoped feed has duplicates.
                int batchSize=Math.Min(512,Math.Max(1,8192/Math.Max(count,1)));
                for(int offset=0;offset<inputs.Count;offset+=batchSize)
                {
                    ct.ThrowIfCancellationRequested();
                    var batch=new string[Math.Min(batchSize,inputs.Count-offset)];
                    for(int i=0;i<batch.Length;i++)
                        batch[i]=caseSensitive?inputs[offset+i]:FeedIndex.Fold(inputs[offset+i]);
                    inputTable.Value=FeedCatalog.Pack(batch);
                    using var r=c.ExecuteReader();
                    while(r.Read())
                    {
                        ct.ThrowIfCancellationRequested();
                        int pos=offset+r.GetInt32(0);
                        items.Add(new(pos,inputs[pos],r.GetInt64(1),r.GetInt32(2),r.GetInt64(3)>1,complete,
                            r.GetInt64(4),r.GetBoolean(5)));
                    }
                }
                return true;
            });
            return new(items,MissingIndexes,complete,HasOmissions?FeedCatalog.ValuesOmitted:complete?null:"MissingIndexes");
        }
        catch(Exception ex) when(ex is OperationCanceledException or SqliteException or TimeoutException)
        {
            for(int i=items.Count;i<inputs.Count;i++) items.Add(new(i,inputs[i],0,0,false,false) { Evaluated=false });
            return new(items,MissingIndexes,false,ex is OperationCanceledException?"Canceled":ex is TimeoutException?"Timeout":"DatabaseError");
        }
    }
}
