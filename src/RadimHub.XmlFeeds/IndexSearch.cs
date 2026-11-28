using System.Text;
using Microsoft.Data.Sqlite;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum MatchMode { Exact, Prefix, Words, Phrase, WordPrefix, Substring }
public sealed record FeedScope(Guid[]? Feeds=null,Guid[]? Groups=null,bool All=false);
public sealed record ValueFilter(Guid[]? Fields=null,string[]? Categories=null,string[]? Paths=null,bool Interpreted=false);
public enum SearchOrder { Relevance, ValueId }
public sealed record SearchOptions(MatchMode Mode=MatchMode.Exact,bool CaseSensitive=true,int PageSize=50,
    int Maximum=10000,TimeSpan? Timeout=null,SearchOrder Order=SearchOrder.Relevance);
public sealed record SearchHit(GenerationIdentity Identity,long Ordinal,long ValueId,string Path,long Occurrence,
    string Value,Guid? Field,string? Category);
public sealed record IndexedPath(int PathId,PathStatistics Statistics);
public sealed record RecordDetail(GenerationIdentity Identity,long Ordinal,string Path,long Occurrence,bool Limited,
    DetailEvent[] Events,IReadOnlyDictionary<int,NodePath> Paths);
public enum BulkDisposition { Found, NotFound, Unknown }
public sealed record BulkMatch(int Position,string Input,long Matches,int Feeds,bool MultipleInFeed,bool ScopeComplete=true)
{
    public BulkDisposition Disposition=>Matches>0?BulkDisposition.Found:ScopeComplete?BulkDisposition.NotFound:BulkDisposition.Unknown;
}
public sealed record BulkResults(IReadOnlyList<BulkMatch> Items,IReadOnlyList<Guid> MissingIndexes,bool Complete,string? Diagnostic);

public sealed partial class FeedCatalog
{
    public IndexSearch OpenNavigation(FeedScope scope,TimeSpan? lifetime=null) =>
        OpenSession(scope,null,false,lifetime,navigation:true);

    public IndexSearch OpenSearch(FeedScope scope,ValueFilter? filter=null,bool requireTrigram=false,TimeSpan? lifetime=null) =>
        OpenSession(scope,filter,requireTrigram,lifetime,navigation:false);

    private IndexSearch OpenSession(FeedScope scope,ValueFilter? filter,bool requireTrigram,TimeSpan? lifetime,bool navigation)
    {
        filter??=new();
        var lease=lifetime??TimeSpan.FromMinutes(10);
        if (lease<TimeSpan.FromSeconds(1) || lease>TimeSpan.FromHours(24) ||
            scope.Feeds?.Length>4096 || scope.Groups?.Length>4096 || filter.Fields?.Length>64 ||
            filter.Categories?.Length>64 || filter.Paths?.Length>512 || filter.Paths?.Any(p=>p.Length>16384)==true ||
            filter.Categories?.Any(p=>p.Length>64)==true) throw new ArgumentOutOfRangeException(nameof(scope));
        filter=new(filter.Fields?.ToArray(),filter.Categories?.ToArray(),filter.Paths?.ToArray(),filter.Interpreted);
        var session=Guid.NewGuid().ToString();
        return Use(s=>{
            s.Exec("DELETE FROM GenerationPins WHERE expires<=unixepoch()");
            var missing=new List<Guid>();
            var identities=new List<GenerationIdentity>();
            long expires=DateTimeOffset.UtcNow.Add(lease).ToUnixTimeSeconds();
            using var query=s.Command("""
                SELECT f.id,d.g,d.definition,d.revision,d.id,d.acquisition,d.hash FROM Feeds f
                LEFT JOIN FeedGenerations d ON d.feed=f.id AND d.state='Active'
                WHERE $p0 OR f.id IN (SELECT value FROM json_each($p1)) OR f.id IN
                (SELECT feed FROM FeedGroupMembers WHERE grp IN (SELECT value FROM json_each($p2))) ORDER BY f.id LIMIT 4097
                """,scope.All,Pack(scope.Feeds??[]),Pack(scope.Groups??[]));
            using var reader=query.ExecuteReader();
            int count=0,pinned=0;
            while(reader.Read())
            {
                if (++count>4096) throw new InvalidOperationException("FeedScopeBudget");
                var feed=reader.GetGuid(0);
                if (reader.IsDBNull(1)) {missing.Add(feed);continue;}
                var def=Decode<IndexDefinition>(reader.GetString(2));
                var plan=!reader.IsDBNull(3)?Revision(s,reader.GetGuid(3)).Plan:null;
                if (!navigation && (def.Mode==IndexMode.Structural || requireTrigram && !def.Trigram || !Covers(def,plan,filter)))
                {missing.Add(feed);continue;}
                s.Exec("INSERT INTO GenerationPins VALUES($p0,$p1,$p2)",session,reader.GetInt64(1),expires);
                identities.Add(new(feed,reader.GetGuid(4),reader.IsDBNull(5)?null:reader.GetGuid(5),reader.GetString(6),plan==null?null:reader.GetGuid(3)));
                pinned++;
            }
            foreach(var explicitFeed in scope.Feeds?.Distinct()??Enumerable.Empty<Guid>())
                if (s.One("SELECT id FROM Feeds WHERE id=$p0",explicitFeed.ToString())==null) throw new KeyNotFoundException("FeedMissing");
            foreach(var group in scope.Groups?.Distinct()??Enumerable.Empty<Guid>())
                if (s.One("SELECT id FROM FeedGroups WHERE id=$p0",group.ToString())==null) throw new KeyNotFoundException("GroupMissing");
            return new IndexSearch(this,session,filter,requireTrigram,pinned,expires,missing.AsReadOnly(),identities.AsReadOnly(),navigation);
        });
    }

    private static bool Covers(IndexDefinition definition,MappingPlan? plan,ValueFilter filter)
    {
        if (plan==null)
            return filter.Fields is not {Length:>0} && filter.Categories is not {Length:>0} && !filter.Interpreted &&
                (definition.Mode==IndexMode.Full || filter.Paths==null || filter.Paths.All(p=>definition.Paths!.Contains(p)));
        var fields=plan.Fields.Where(f=>definition.Fields==null || definition.Fields.Contains(f.FieldId)).ToArray();
        var paths=MappingRules.FieldPaths(plan with {Fields=fields});
        return (filter.Fields??[]).All(f=>paths.ContainsKey(f)) &&
            (filter.Categories??[]).All(c=>fields.Any(f=>f.Category==c)) &&
            (filter.Paths??[]).All(p=>paths.Values.Contains(p));
    }
}

public sealed class IndexSearch : IDisposable
{
    private readonly FeedCatalog catalog;
    private readonly string session;
    private readonly ValueFilter filter;
    private readonly bool trigram;
    private readonly int count;
    private long expires;
    private readonly bool navigation;
    public IReadOnlyList<GenerationIdentity> Generations {get;}
    public IReadOnlyList<Guid> MissingIndexes {get;}
    internal IndexSearch(FeedCatalog catalog,string session,ValueFilter filter,bool trigram,int count,long expires,IReadOnlyList<Guid> missing,IReadOnlyList<GenerationIdentity> identities,bool navigation)
    {
        this.catalog=catalog; this.session=session; this.filter=filter; this.trigram=trigram;
        this.count=count; this.expires=expires; MissingIndexes=missing; Generations=identities; this.navigation=navigation;
    }
    private void CheckLease(Session s)
    {
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds()>=Interlocked.Read(ref expires) ||
            !Equals(s.One("SELECT count(*) FROM GenerationPins WHERE session=$p0 AND expires>unixepoch()",session),(long)count))
            throw new InvalidOperationException("SearchExpiredRepeatSearch");
    }
    public void Renew(TimeSpan lifetime)
    {
        if (lifetime<TimeSpan.FromSeconds(1) || lifetime>TimeSpan.FromHours(24)) throw new ArgumentOutOfRangeException(nameof(lifetime));
        long until=catalog.Use(s=>{
            CheckLease(s);
            var expiry=DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
            s.Exec("UPDATE GenerationPins SET expires=$p1 WHERE session=$p0",session,expiry);
            return expiry;
        });
        Interlocked.Exchange(ref expires,until);
    }
    public void Dispose()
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
            options.PageSize is <1 or >1000 || options.Maximum is <1 or >1_000_000)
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
        private long id,rank=-1;
        private int returned;
        internal SearchPages(IndexSearch search,string text,SearchOptions options)=>(this.search,this.text,this.options)=(search,text,options);
        public IReadOnlyList<SearchHit> Next(CancellationToken cancellation=default)
        {
            int take=Math.Min(options.PageSize,options.Maximum-returned);
            if (take==0) return [];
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
                c.CommandText=$"""
                    SELECT d.feed,d.id,d.acquisition,d.hash,d.revision,v.ordinal,v.id,p.canonical,r.occurrence,
                        v.text,v.field,v.category,{score} AS relevance
                    FROM GenerationPins pin JOIN FeedGenerations d ON d.g=pin.g
                    JOIN IndexedValues v ON v.g=d.g {join}
                    JOIN StructurePaths p ON p.g=v.g AND p.path=v.path JOIN Records r ON r.g=v.g AND r.ordinal=v.ordinal
                    WHERE pin.session=$session AND {condition} {search.Filters(c)}
                    AND {(score=="0"?"v.id>$last":$"({score},v.id)>($rank,$last)")} ORDER BY relevance,v.id LIMIT $take
                    """;
                c.Parameters.AddWithValue("$session",search.session);
                c.Parameters.AddWithValue("$rank",rank);
                c.Parameters.AddWithValue("$last",id);
                c.Parameters.AddWithValue("$take",take);
                using var r=c.ExecuteReader();
                var hits=new List<SearchHit>();
                long lastRank=rank;
                while(r.Read())
                {
                    ct.ThrowIfCancellationRequested();
                    hits.Add(new(Identity(r),r.GetInt64(5),r.GetInt64(6),r.GetString(7),r.GetInt64(8),r.GetString(9),
                        r.IsDBNull(10)?null:r.GetGuid(10),r.IsDBNull(11)?null:r.GetString(11)));
                    lastRank=r.GetInt64(12);
                }
                return (hits,lastRank);
            });
            if (result.hits.Count>0) { id=result.hits[^1].ValueId; rank=result.lastRank; }
            returned=result.hits.Count<take?options.Maximum:returned+result.hits.Count;
            return result.hits;
        }
    }

    private static GenerationIdentity Identity(SqliteDataReader r)=>new(r.GetGuid(0),r.GetGuid(1),
        r.IsDBNull(2)?null:r.GetGuid(2),r.GetString(3),r.IsDBNull(4)?null:r.GetGuid(4));

    public IReadOnlyList<IndexedPath> Structure(Guid generation,int afterPath=0,int limit=100,CancellationToken cancellation=default)
    {
        if (limit is <1 or >512) throw new ArgumentOutOfRangeException(nameof(limit));
        return Read(null,cancellation,(s,ct)=>{
            using var c=s.Command("""
            SELECT p.path,p.stats FROM StructurePaths p JOIN FeedGenerations d ON d.g=p.g JOIN GenerationPins pin ON pin.g=d.g
            WHERE pin.session=$p0 AND d.id=$p1 AND p.path>$p2 ORDER BY p.path LIMIT $p3
            """,session,generation.ToString(),afterPath,limit);
            using var r=c.ExecuteReader();
            var rows=new List<IndexedPath>();
            while(r.Read()) rows.Add(new(r.GetInt32(0),System.Text.Json.JsonSerializer.Deserialize<PathStatistics>(r.GetString(1))!));
            return rows;
        });
    }

    public RecordDetail OpenNode(GenerationIdentity identity,string path,long occurrence,CancellationToken cancellation=default)
    {
        var ordinal=Read(null,cancellation,(s,ct)=>s.One("""
            SELECT r.ordinal FROM FeedGenerations d JOIN GenerationPins pin ON pin.g=d.g
            JOIN StructurePaths p ON p.g=d.g JOIN Records r ON r.g=d.g AND r.path=p.path
            WHERE pin.session=$p0 AND d.id=$p1 AND p.canonical=$p2 AND r.occurrence=$p3
            """,session,identity.GenerationId.ToString(),path,occurrence));
        if (ordinal is not long n) throw new KeyNotFoundException("NodeMissing");
        return OpenDetail(identity,n,cancellation);
    }

    public RecordDetail OpenDetail(GenerationIdentity identity,long ordinal,CancellationToken cancellation=default)=>
        Read(null,cancellation,(s,ct)=>{
            using var c=s.Command("""
                SELECT d.feed,d.id,d.acquisition,d.hash,d.revision,p.canonical,r.occurrence,r.detail,r.limited,r.g
                FROM FeedGenerations d JOIN GenerationPins pin ON pin.g=d.g JOIN Records r ON r.g=d.g
                JOIN StructurePaths p ON p.g=r.g AND p.path=r.path
                WHERE pin.session=$p0 AND d.id=$p1 AND r.ordinal=$p2
                """,session,identity.GenerationId.ToString(),ordinal);
            using var r=c.ExecuteReader();
            if (!r.Read() || Identity(r)!=identity) throw new KeyNotFoundException("DetailMissingRepeatSearch");
            var events=MappingWire.Decode<DetailEvent[]>((byte[])r[7]);
            using var paths=s.Command("""
                SELECT path,stats FROM StructurePaths WHERE g=$p0 AND path IN (SELECT value FROM json_each($p1))
                """,r.GetInt64(9),FeedCatalog.Pack(events.Select(e=>e.Path).Distinct()));
            using var pr=paths.ExecuteReader();
            var names=new Dictionary<int,NodePath>();
            while(pr.Read()) names.Add(pr.GetInt32(0),System.Text.Json.JsonSerializer.Deserialize<PathStatistics>(pr.GetString(1))!.Path);
            return new RecordDetail(identity,ordinal,r.GetString(5),r.GetInt64(6),r.GetBoolean(8),events,names);
        });

    public BulkResults Bulk(IReadOnlyList<string> inputs,bool caseSensitive=true,TimeSpan? timeout=null,CancellationToken cancellation=default)
    {
        if (navigation) throw new InvalidOperationException("NavigationSession");
        if (inputs.Count>10000 || inputs.Any(t=>t==null || t.Length>2048) || inputs.Sum(t=>(long)t.Length)>4_000_000)
            throw new ArgumentOutOfRangeException(nameof(inputs));
        var items=new List<BulkMatch>(inputs.Count);
        try
        {
            Read(timeout,cancellation,(s,ct)=>{
                // json_each supplies a bounded ordinal input table. CROSS JOIN fixes the lookup order.
                using var c=s.Command("");
                string column=caseSensitive?"text":"folded";
                string index=caseSensitive?"ValueExact":"ValueFolded";
                c.CommandText=$"""
                    WITH perfeed AS MATERIALIZED (
                      SELECT w.key AS pos,(SELECT count(*) FROM IndexedValues v INDEXED BY {index}
                        JOIN StructurePaths p ON p.g=v.g AND p.path=v.path
                        WHERE v.g=pin.g AND v.{column}=w.value {Filters(c)}) AS n
                      FROM json_each($inputs) w LEFT JOIN GenerationPins pin ON pin.session=$session)
                    SELECT pos,sum(n),sum(n>0),max(n) FROM perfeed GROUP BY pos ORDER BY pos
                    """;
                var inputTable=c.Parameters.Add("$inputs",SqliteType.Text);
                c.Parameters.AddWithValue("$session",session);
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
                        items.Add(new(pos,inputs[pos],r.GetInt64(1),r.GetInt32(2),r.GetInt64(3)>1,MissingIndexes.Count==0));
                    }
                }
                return true;
            });
            return new(items,MissingIndexes,MissingIndexes.Count==0,MissingIndexes.Count==0?null:"MissingIndexes");
        }
        catch(Exception ex) when(ex is OperationCanceledException or SqliteException or TimeoutException)
        {
            for(int i=items.Count;i<inputs.Count;i++) items.Add(new(i,inputs[i],0,0,false,false));
            return new(items,MissingIndexes,false,ex is OperationCanceledException?"Canceled":ex is TimeoutException?"Timeout":"DatabaseError");
        }
    }
}
