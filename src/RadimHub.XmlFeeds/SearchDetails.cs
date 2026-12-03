using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public enum SearchCoverageKind { Complete, PartialFields, NoIndex, StructureOnly, IncompatibleMode, NoTrigram, MissingFieldOrPath }
public sealed record SearchCoverage(Guid Feed, GenerationIdentity? Identity, SearchCoverageKind Kind);
public sealed record SearchRecord(GenerationIdentity Identity, long Ordinal);
public sealed record SearchUnitLink(int OriginalIndex,UnitProvenance? Conversion=null);
public enum SearchNormalizationStatus { Unproven, Declared, ManualVerified, ManualAssumed, Default, Override, Unknown }
public sealed record SearchValue(SearchRecord Record, long Id, Guid? Field, bool Interpreted, string Path, string? Text, bool Omitted)
{
    public SearchUnitLink? Unit {get;init;}
    internal bool UnitProvenanceOmitted {get;init;}

    /// <summary>Classification of this indexed value. Field definitions alone do not establish a conversion.</summary>
    public SearchNormalizationStatus Normalization => ClassifyUnit(Unit?.Conversion,Omitted || UnitProvenanceOmitted);

    internal static SearchNormalizationStatus ClassifyUnit(UnitProvenance? conversion,bool unavailable=false) =>
        unavailable ? SearchNormalizationStatus.Unknown : conversion?.Origin switch
        {
            UnitOrigin.Declared=>SearchNormalizationStatus.Declared,
            UnitOrigin.ManualVerified=>SearchNormalizationStatus.ManualVerified,
            UnitOrigin.ManualAssumed=>SearchNormalizationStatus.ManualAssumed,
            UnitOrigin.DefaultVerified or UnitOrigin.DefaultAssumed=>SearchNormalizationStatus.Default,
            UnitOrigin.OverrideVerified or UnitOrigin.OverrideAssumed=>SearchNormalizationStatus.Override,
            _=>SearchNormalizationStatus.Unproven
        };
}
public sealed record SearchValuePage(IReadOnlyList<SearchValue> Rows, bool More)
{
    public IReadOnlyList<SearchFieldOmission> Omissions { get; init; }=[];
}
public sealed record SearchOrigin(GenerationIdentity Identity, IndexDefinition Definition, MappingRevision? Revision, DateTimeOffset? Acquired);
public sealed record SearchFieldAvailability(Guid Id,string Name,string? Category,Interpretation Type,bool Indexed);

public sealed partial class IndexSearch
{
    public bool HasNewerGenerations(CancellationToken cancellation=default)=>Read(null,cancellation,(s,_)=>
        s.One("""
            SELECT 1 FROM json_each($p0) q
            LEFT JOIN FeedGenerations d ON d.feed=json_extract(q.value,'$.Feed') AND d.state='Active'
            WHERE d.id IS NOT json_extract(q.value,'$.Generation') LIMIT 1
            """,FeedCatalog.Pack(Coverage.Select(c=>new { c.Feed, Generation=c.Identity?.GenerationId })))!=null);

    public IReadOnlyList<SearchFieldAvailability> Fields(CancellationToken cancellation=default) => Read(null,cancellation,(s,ct) =>
    {
        using var c=s.Command("""
            SELECT json_extract(x.value,'$.FieldId'),max(json_extract(x.value,'$.Name')),max(json_extract(x.value,'$.Category')),
                max(json_extract(x.value,'$.Type')),max(
                    json_type(d.definition,'$.Fields') IS NULL OR json_type(d.definition,'$.Fields')='null' OR
                    EXISTS(SELECT 1 FROM json_each(d.definition,'$.Fields') field WHERE field.value=json_extract(x.value,'$.FieldId')))
            FROM GenerationPins pin JOIN FeedGenerations d ON d.g=pin.g JOIN MappingRevisions v ON v.id=d.revision
            CROSS JOIN json_each(v.definition,'$.Plan.Fields') x
            WHERE pin.session=$p0 GROUP BY json_extract(x.value,'$.FieldId') LIMIT 4096
            """,session);
        using var r=c.ExecuteReader();
        var fields=new List<SearchFieldAvailability>();
        while(r.Read())
        {
            ct.ThrowIfCancellationRequested();
            fields.Add(new(r.GetGuid(0),r.GetString(1),r.IsDBNull(2)?null:r.GetString(2),(Interpretation)r.GetInt32(3),r.GetBoolean(4)));
        }
        return fields;
    });

    public SearchOrigin Origin(GenerationIdentity identity,CancellationToken cancellation=default) => Read(null,cancellation,(s,_) =>
    {
        using var c=s.Command("""
            SELECT d.feed,d.id,d.acquisition,d.hash,d.revision,d.definition,v.definition,a.acquired
            FROM GenerationPins pin JOIN FeedGenerations d ON d.g=pin.g
            LEFT JOIN MappingRevisions v ON v.id=d.revision LEFT JOIN FeedAcquisitions a ON a.id=d.acquisition
            WHERE pin.session=$p0 AND d.id=$p1
            """,session,identity.GenerationId.ToString());
        using var rows=c.ExecuteReader();
        if(!rows.Read() || Identity(rows)!=identity) throw new KeyNotFoundException("DetailMissingRepeatSearch");
        return new SearchOrigin(identity,System.Text.Json.JsonSerializer.Deserialize<IndexDefinition>(rows.GetString(5))!,
                rows.IsDBNull(6)?null:System.Text.Json.JsonSerializer.Deserialize<MappingRevision>(rows.GetString(6)),
                rows.IsDBNull(7)?null:rows.GetDateTimeOffset(7));
    });

    /// <summary>A bounded projection for one visible page. Includes retained occurrences for incomplete fields.</summary>
    public SearchValuePage Project(IReadOnlyList<SearchRecord> records, IReadOnlyList<Guid> fields, CancellationToken cancellation=default)
    {
        if (records.Count>100 || fields.Count>16) throw new ArgumentOutOfRangeException(nameof(records));
        if (records.Count==0 || fields.Count==0) return new([],false);
        return ReadValues(records.Distinct().ToArray(),fields.ToArray(),0,1600,1<<20,cancellation);
    }

    /// <summary>The first page includes omission evidence unless the caller has loaded it in a batch.</summary>
    public SearchValuePage RecordValues(SearchRecord record,long after=0,int limit=128,CancellationToken cancellation=default,
        bool includeOmissions=true)
    {
        if (after<0 || limit is <1 or >256) throw new ArgumentOutOfRangeException(nameof(limit));
        return ReadValues([record],null,after,limit,1<<20,cancellation,includeOmissions && after==0);
    }

    public IReadOnlyList<SearchFieldOmission> ValueOmissions(IReadOnlyList<SearchRecord> records,CancellationToken cancellation=default) =>
        ValueOmissions(records,false,cancellation);

    internal IReadOnlyList<SearchFieldOmission> ValueOmissions(IReadOnlyList<SearchRecord> records,bool includeParameterPaths,
        CancellationToken cancellation)
    {
        if(records.Count>100) throw new ArgumentOutOfRangeException(nameof(records));
        var selected=records.Distinct().ToArray();
        ValidateRecords(selected);
        return Read(null,cancellation,(s,ct)=>ReadSearchOmissions(s,selected,FeedCatalog.Pack(selected),null,ct,includeParameterPaths));
    }

    private SearchFieldOmission[] ReadSearchOmissions(Session s,SearchRecord[] records,string requested,string? selected,CancellationToken ct,
        bool includeParameterPaths=false)
    {
        var omissions=ReadOmissions(s,"""
            WITH chosen AS MATERIALIZED (
                SELECT CAST(q.key AS INTEGER) AS ordinal,r.bodyG,r.bodyOrdinal,d.revision
                FROM json_each($p1) q JOIN FeedGenerations d ON d.id=json_extract(q.value,'$.Identity.GenerationId')
                JOIN GenerationPins pin ON pin.g=d.g AND pin.session=$p0
                JOIN Records r ON r.g=d.g AND r.ordinal=json_extract(q.value,'$.Ordinal')
            )
            """,selected,ct,session,requested).SelectMany(r=>r.Value.Select(field=>
                new SearchFieldOmission(records[(int)r.Key],field.Field,field.Owner,field.Evidence))).ToArray();
        if(!includeParameterPaths) return omissions;
        var revisions=omissions.Where(o=>o.Field!=o.Owner).Select(o=>o.Record.Identity.RevisionId).OfType<Guid>().Distinct().ToArray();
        if(revisions.Length==0) return omissions;

        using var command=s.Command("SELECT id,definition FROM MappingRevisions WHERE id IN (SELECT value FROM json_each($p0))",
            FeedCatalog.Pack(revisions));
        using var rows=command.ExecuteReader();
        var paths=new Dictionary<Guid,IReadOnlyDictionary<Guid,string>>();
        while(rows.Read())
        {
            ct.ThrowIfCancellationRequested();
            var revision=System.Text.Json.JsonSerializer.Deserialize<MappingRevision>(rows.GetString(1))!;
            paths.Add(rows.GetGuid(0),MappingRules.ParameterPaths(revision.Plan));
        }
        return omissions.Select(o=>o.Field!=o.Owner && o.Record.Identity.RevisionId is Guid revision &&
            paths.TryGetValue(revision,out var bindingPaths)?o with {ParameterPath=bindingPaths.GetValueOrDefault(o.Field)}:o).ToArray();
    }

    private void ValidateRecords(SearchRecord[] records)
    {
        var generations=Generations.ToHashSet();
        if(records.Any(r=>!generations.Contains(r.Identity) || r.Ordinal<1)) throw new KeyNotFoundException("DetailMissingRepeatSearch");
    }

    private SearchValuePage ReadValues(SearchRecord[] records,Guid[]? fields,long after,int limit,int bytes,CancellationToken cancellation,
        bool includeOmissions=true)
    {
        ValidateRecords(records);
        return Read(null,cancellation,(s,ct) =>
        {
            string requested=FeedCatalog.Pack(records);
            string? selected=fields==null?null:FeedCatalog.Pack(fields);
            var omissions=includeOmissions?ReadSearchOmissions(s,records,requested,selected,ct):[];
            // Keep the first-value projection for complete fields and prioritize it within the page budget.
            string select=fields==null
                ? "JOIN IndexedValues v ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal AND v.id>$p2 AND v.parameter=0"
                : """
                  CROSS JOIN json_each($p3) field
                  JOIN IndexedValues first ON first.id=(SELECT min(x.id) FROM IndexedValues x
                      WHERE x.g=r.bodyG AND x.ordinal=r.bodyOrdinal AND x.field=field.value AND x.interpreted=1 AND x.parameter=0)
                  JOIN IndexedValues v INDEXED BY ValueRecord ON v.g=r.bodyG AND v.ordinal=r.bodyOrdinal
                      AND v.field=first.field AND v.interpreted=1 AND v.parameter=0
                      AND (v.id=first.id OR EXISTS(SELECT 1 FROM IndexOmittedValues o
                          WHERE o.g=r.bodyG AND o.ordinal=r.bodyOrdinal AND o.field=first.field))
                  """;
            string units=fields==null?"v.unit,coalesce(length(CAST(v.unit AS BLOB)),0),0":"NULL,0,v.unit IS NOT NULL";
            string order=fields==null?"q.key,v.id":"v.id<>first.id,q.key,v.id";
            using var c=s.Command($"""
                SELECT q.key,v.id,v.field,v.interpreted,p.canonical,v.text,
                    length(CAST(p.canonical AS BLOB)),length(CAST(v.text AS BLOB)),{units}
                FROM json_each($p1) q JOIN FeedGenerations d ON d.id=json_extract(q.value,'$.Identity.GenerationId')
                JOIN GenerationPins pin ON pin.g=d.g AND pin.session=$p0
                JOIN Records r ON r.g=d.g AND r.ordinal=json_extract(q.value,'$.Ordinal')
                {select} JOIN StructurePaths p ON p.g=v.g AND p.path=v.path
                ORDER BY {order} LIMIT $p4
                """,session,requested,after,selected,limit+1);
            using var rows=c.ExecuteReader();
            var result=new List<SearchValue>();
            while(rows.Read())
            {
                ct.ThrowIfCancellationRequested();
                int charge=160+(int)Math.Min(1<<20,2*(rows.GetInt64(6)+rows.GetInt64(7)+rows.GetInt64(9)));
                if (result.Count==limit || (fields==null && charge>bytes && result.Count>0)) return new SearchValuePage(result,true) {Omissions=omissions};
                bool omitted=charge>bytes || (fields!=null && rows.GetInt64(7)>8192);
                bytes=Math.Max(0,bytes-(omitted?160:charge));
                result.Add(new(records[rows.GetInt32(0)],rows.GetInt64(1),rows.IsDBNull(2)?null:rows.GetGuid(2),
                    rows.GetBoolean(3),omitted?"":rows.GetString(4),omitted?null:rows.GetString(5),omitted)
                {
                    Unit=!omitted && !rows.IsDBNull(8)?MappingWire.Decode<SearchUnitLink>(System.Text.Encoding.UTF8.GetBytes(rows.GetString(8))):null,
                    UnitProvenanceOmitted=rows.GetBoolean(10)
                });
            }
            return new SearchValuePage(result,false) {Omissions=omissions};
        });
    }
}
