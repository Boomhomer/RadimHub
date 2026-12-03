using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record MappingBackup(SemanticCategory[] Categories,MappingRevision[] Revisions,
    StructureSnapshot[]? History=null,SchemaComparison[]? Comparisons=null,StructureObservation[]? Observations=null);

public sealed partial class FeedCatalog
{
    private static readonly string[] BuiltInCategories =
        ["gtin|EAN / GTIN / Barcode|ean|barcode","mpn|Manufacturer Part Number|pn|partnumber","sku|SKU",
         "name|Product Name|name|title","brand|Brand","description|Description","category|Category","price|Price",
         "currency|Currency","vat|VAT","quantity|Stock Quantity|stock","availability|Availability",
         "url|Product URL|link","image|Image URL|image_url","weight|Weight","width|Width","height|Height","depth|Depth",
         "country|Country of Origin|country_of_origin","taric|TARIC"];

    internal static IEnumerable<string> BuiltInCategoryKeys => BuiltInCategories.Select(value => value[..value.IndexOf('|')]);

    private static void MigrateMapping(Session s)
    {
        s.Exec("""
            CREATE TABLE SemanticCategories(key TEXT PRIMARY KEY,definition TEXT NOT NULL,builtin INTEGER NOT NULL);
            CREATE TABLE MappingProfiles(id TEXT PRIMARY KEY,feed TEXT NOT NULL REFERENCES Feeds ON DELETE CASCADE);
            CREATE TABLE MappingRevisions(id TEXT PRIMARY KEY,profile TEXT NOT NULL REFERENCES MappingProfiles ON DELETE CASCADE,
                number INTEGER NOT NULL,definition TEXT NOT NULL,UNIQUE(profile,number));
            CREATE TABLE StructureHistory(id TEXT PRIMARY KEY,feed TEXT NOT NULL REFERENCES Feeds ON DELETE CASCADE,
                hash TEXT NOT NULL,algorithm INTEGER NOT NULL,definition TEXT NOT NULL,UNIQUE(feed,hash,algorithm));
            CREATE TABLE StructureComparisons(previous TEXT NOT NULL REFERENCES StructureHistory ON DELETE CASCADE,
                current TEXT NOT NULL REFERENCES StructureHistory ON DELETE CASCADE,
                revision TEXT REFERENCES MappingRevisions ON DELETE CASCADE,definition TEXT NOT NULL,UNIQUE(previous,current,revision));
            CREATE UNIQUE INDEX UnmappedComparison ON StructureComparisons(previous,current) WHERE revision IS NULL;
            PRAGMA user_version=3;
            """);
        foreach (string item in BuiltInCategories)
        {
            var values=item.Split('|');
            Category(s,new(values[0],values[1],values[2..]),true);
        }
    }

    private static void Category(Session s,SemanticCategory c,bool builtin=false)
    {
        Policy.Check(c.Key is {Length:>0 and <=64} && c.Key.All(ch=>char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_') &&
            c.Name is {Length:>0 and <=256} && c.Aliases is {Length:<=32} && c.Aliases.All(a=>a.Length is >0 and <=128));
        var data=Pack(c);
        var old=s.One("SELECT definition FROM SemanticCategories WHERE key=$p0",c.Key);
        if (old!=null) {Policy.Check(Equals(old,data));return;}
        s.Exec("INSERT INTO SemanticCategories VALUES($p0,$p1,$p2)",c.Key,data,builtin);
    }
    public void AddCategory(SemanticCategory category)=>Use(s=>{Category(s,category);return true;});
    public IReadOnlyList<SemanticCategory> Categories()=>Use(s=>s.Strings("SELECT definition FROM SemanticCategories ORDER BY key")
        .Select(Decode<SemanticCategory>).ToArray(),false);

    private static void ValidatePlan(Session s,MappingPlan plan)
    {
        _=MappingRules.FieldPaths(plan);
        Policy.Check(MappingWire.Encode(plan).Length<MappingWire.RequestLimit-512);
        foreach(var f in plan.Fields)
        {
            if(f.Category!=null) Policy.Check(s.One("SELECT 1 FROM SemanticCategories WHERE key=$p0",f.Category)!=null);
            if(f.Parameters!=null && FindField(s,f.FieldId) is not { Key:"parameters" })
                throw new InvalidDataException("MappingSemanticMismatch");
        }
    }
    private static MappingRevision InsertRevision(Session s,MappingRevision revision)
    {
        ValidatePlan(s,revision.Plan);
        Policy.Check(revision.ProfileId!=Guid.Empty && revision.RevisionId!=Guid.Empty && revision.Number>0);
        string profile=revision.ProfileId.ToString(),feed=revision.FeedId.ToString();
        s.Exec("INSERT INTO MappingProfiles VALUES($p0,$p1) ON CONFLICT(id) DO NOTHING",profile,feed);
        Policy.Check(Equals(s.One("SELECT feed FROM MappingProfiles WHERE id=$p0",profile),feed));
        s.Exec("INSERT INTO MappingRevisions VALUES($p0,$p1,$p2,$p3)",revision.RevisionId.ToString(),profile,revision.Number,Pack(revision));
        return revision;
    }
    private static MappingRevision Revision(Session s,Guid id)=>Decode<MappingRevision>(
        s.One("SELECT definition FROM MappingRevisions WHERE id=$p0",id.ToString()) as string ?? throw new KeyNotFoundException("MappingRevision"));
    public MappingRevision LoadRevision(Guid id)=>Use(s=>Revision(s,id),false);
    public IReadOnlyList<MappingRevision> Revisions(Guid feed)=>Use(s=>s.Strings("""
        SELECT definition FROM MappingRevisions r JOIN MappingProfiles p ON r.profile=p.id
        WHERE p.feed=$p0 ORDER BY p.id,r.number
        """,feed.ToString()).Select(Decode<MappingRevision>).ToArray(),false);
    public MappingRevision CreateDraft(Guid feed,MappingPlan plan)=>Use(s=>InsertRevision(s,
        new(Guid.NewGuid(),Guid.NewGuid(),feed,1,DateTimeOffset.UtcNow,null,plan)));
    public MappingRevision Edit(Guid previous,MappingPlan plan)=>Use(s=>
    {
        var old=Revision(s,previous);
        long latest=(long)s.One("SELECT max(number) FROM MappingRevisions WHERE profile=$p0",old.ProfileId.ToString())!;
        return InsertRevision(s,old with {RevisionId=Guid.NewGuid(),Number=checked((int)latest+1),Created=DateTimeOffset.UtcNow,
            Confirmed=null,Evidence=null,Plan=plan});
    });
    public MappingRevision Duplicate(Guid revision,Guid targetFeed)
    {
        var plan=LoadRevision(revision).Plan;
        return CreateDraft(targetFeed,plan with {Fields=plan.Fields.Select(f=>f.Parameters!=null?f:f with {FieldId=Guid.NewGuid()}).ToArray()});
    }
    public MappingRevision Confirm(Guid revision,Guid structureId,string selectedRecordPath)=>Use(s=>
    {
        var draft=Revision(s,revision);
        if (s.One("""
            SELECT 1 FROM MappingRecordKeys k JOIN MappingRevisions r ON r.id=k.revision WHERE r.profile=$p0 LIMIT 1
            """, draft.ProfileId.ToString())!=null || draft.Plan.Fields.Any(f=>FindField(s,f.FieldId)!=null))
            throw new InvalidOperationException("MappingPreviewRequired");
        return ConfirmRevision(s, revision, structureId, selectedRecordPath);
    });

    private static MappingRevision ConfirmRevision(Session s,Guid revision,Guid structureId,string selectedRecordPath)
    {
        var draft=Revision(s,revision);
        var structure=Snapshot(s,structureId);
        Policy.Check(draft.Confirmed==null && draft.FeedId==structure.FeedId && structure.Complete &&
            draft.Plan.RecordPath==selectedRecordPath && structure.Paths.Any(p=>p.Path.Kind==NodeKind.Element && p.Path.Canonical==selectedRecordPath));
        var confirmed=draft with {Confirmed=DateTimeOffset.UtcNow,Evidence=new(structure.Id,structure.Hash,structure.Algorithm)};
        s.Exec("UPDATE MappingRevisions SET definition=$p1 WHERE id=$p0",revision.ToString(),Pack(confirmed));
        return confirmed;
    }

    private static StructureSnapshot Snapshot(Session s,Guid id)=>Decode<StructureSnapshot>(
        s.One("SELECT definition FROM StructureHistory WHERE id=$p0",id.ToString()) as string ?? throw new KeyNotFoundException("StructureProfile"));
    private static void InsertSnapshot(Session s,StructureSnapshot o)=>s.Exec("INSERT INTO StructureHistory VALUES($p0,$p1,$p2,$p3,$p4)",
        o.Id.ToString(),o.FeedId.ToString(),o.Hash,o.Algorithm,Pack(o));
    internal StructureSnapshot Observe(Guid feed,Acquisition acquisition,MappingResult result,MappingRevision? revision)=>Use(s=>
    {
        Policy.Check(acquisition.Hash==result.Footer.Hash);
        StoreValueLengths(s,acquisition.Hash,result.ValueLengths);
        return ObserveVerified(s,feed,acquisition.AcquisitionId,acquisition.Hash,result.Structure,revision);
    });

    private static StructureSnapshot ObserveVerified(Session s,Guid feed,Guid? acquisitionId,string hash,
        IReadOnlyList<PathStatistics> paths,MappingRevision? revision)
    {
        string feedKey=feed.ToString();
        Policy.Check(revision==null || revision.FeedId==feed);
        var known=s.One("SELECT id FROM StructureHistory WHERE feed=$p0 AND hash=$p1 AND algorithm=$p2",feedKey,hash,SchemaDiff.Algorithm);
        StructureSnapshot current;
        if (known is string id)
        {
            current=Snapshot(s,Guid.Parse(id));
            var fresh=current with {Paths=paths.ToArray(),Shape=SchemaDiff.Fingerprint(paths)};
            if (Pack(PublicSnapshot(current))!=Pack(PublicSnapshot(fresh))) throw new InvalidDataException("HistoryConflict");
            current=fresh; // Return samples from this request without rewriting the archived profile.
        }
        else
        {
            current=new(Guid.NewGuid(),feed,hash,SchemaDiff.Algorithm,SchemaDiff.Fingerprint(paths),
                DateTimeOffset.UtcNow,true,paths.ToArray());
            InsertSnapshot(s,current);
        }
        if (acquisitionId is Guid receipt) ObserveAcquisition(s,receipt,current,revision?.RevisionId);
        return current;
    }
    private static void InsertComparison(Session s,SchemaComparison c)=>s.Exec("""
        INSERT INTO StructureComparisons VALUES($p0,$p1,$p2,$p3) ON CONFLICT DO NOTHING
        """,c.Previous.ToString(),c.Current.ToString(),c.RevisionId?.ToString(),Pack(c));
    public IReadOnlyList<StructureSnapshot> History(params Guid[] feeds)=>Use(s=>feeds.Distinct().SelectMany(id=>
        s.Strings("SELECT definition FROM StructureHistory WHERE feed=$p0 ORDER BY rowid",id.ToString()).Select(Decode<StructureSnapshot>)).ToArray(),false);
    public IReadOnlyList<SchemaComparison> LegacyComparisons(params Guid[] feeds)=>Use(s=>feeds.Distinct().SelectMany(id=>
        s.Strings("""
            SELECT c.definition FROM StructureComparisons c JOIN StructureHistory h ON h.id=c.current WHERE h.feed=$p0 ORDER BY c.rowid
            """,id.ToString()).Select(Decode<SchemaComparison>)).ToArray(),false);

    private static StructureSnapshot PublicSnapshot(StructureSnapshot o)=>o with {
        Paths=o.Paths.Select(p=>p with {Samples=Array.Empty<string>()}).ToArray()};
    private static MappingBackup Backup(Session s,bool history)=>new(
        s.Strings("SELECT definition FROM SemanticCategories WHERE builtin=0 ORDER BY key").Select(Decode<SemanticCategory>).ToArray(),
        s.Strings("SELECT definition FROM MappingRevisions ORDER BY profile,number").Select(Decode<MappingRevision>).ToArray(),
        history?s.Strings("SELECT definition FROM StructureHistory ORDER BY rowid").Select(Decode<StructureSnapshot>).Select(PublicSnapshot).ToArray():null,
        history?s.Strings("SELECT definition FROM StructureComparisons ORDER BY rowid").Select(Decode<SchemaComparison>).ToArray():null,
        history?ReadObservations(s,null):null);
    private static void Restore(Session s,MappingBackup backup,bool history)
    {
        foreach(var c in backup.Categories) Category(s,c);
        foreach(var r in backup.Revisions)
        {
            var old=s.One("SELECT definition FROM MappingRevisions WHERE id=$p0",r.RevisionId.ToString());
            var draft=r with {Confirmed=null,Evidence=null};
            if(old is string existing)
                Policy.Check(Pack(Decode<MappingRevision>(existing) with {Confirmed=null,Evidence=null})==Pack(draft));
            else InsertRevision(s,draft);
        }
        if (!history) return;
        foreach(var o in backup.History??[])
        {
            Policy.Check(o.Id!=Guid.Empty && o.Hash.Length==64 && o.Hash.All(char.IsAsciiHexDigit) && o.Algorithm==SchemaDiff.Algorithm &&
                o.Paths.Length is >0 and <=8192 && o.Paths.All(p=>p.Samples.Count==0 && p.Occurrences is >0 and <=100_000_000 && p.ParentCount>0 &&
                    p.ParentsContaining>0 && p.ParentsContaining<=p.ParentCount && p.Minimum>=0 && p.Maximum>=p.Minimum &&
                    p.Maximum<=p.Occurrences && p.Empty>=0 && p.Nonempty>=0 && p.WhitespaceOnly>=0 &&
                    checked(p.Empty+p.Nonempty+p.WhitespaceOnly)==p.Occurrences && Enum.IsDefined(p.Path.Kind) &&
                    p.Path.Canonical.Length is >0 and <=65536) &&
                o.Paths.Select(p=>p.Path.Canonical).Distinct().Count()==o.Paths.Length && o.Shape==SchemaDiff.Fingerprint(o.Paths));
            var keys=o.Paths.Select(p=>p.Path.Canonical).ToHashSet();
            Policy.Check(o.Paths.Select(p=>MappingRules.ParentPath(p.Path)).All(parent=>parent.Length==0 || keys.Contains(parent)));
            if(s.One("SELECT 1 FROM StructureHistory WHERE id=$p0",o.Id.ToString())==null) InsertSnapshot(s,o);
            else Policy.Check(Pack(PublicSnapshot(Snapshot(s,o.Id)))==Pack(o));
        }
        foreach(var c in backup.Comparisons??[])
        {
            // Preserve v3 findings with their original semantics, outside the acquisition timeline.
            var left=Snapshot(s,c.Previous);
            var right=Snapshot(s,c.Current);
            var revision=c.RevisionId is Guid id?Revision(s,id):null;
            Policy.Check(c.PreviousAcquisition==null && c.CurrentAcquisition==null && left.FeedId==right.FeedId &&
                left.Algorithm==right.Algorithm && (revision==null || revision.FeedId==left.FeedId));
            Policy.Check(Pack(SchemaDiff.CompareLegacy(left,right,revision))==Pack(c));
            var existing=s.One("""
                SELECT definition FROM StructureComparisons WHERE previous=$p0 AND current=$p1 AND revision IS $p2
                """,c.Previous.ToString(),c.Current.ToString(),c.RevisionId?.ToString());
            if(existing is string archived) Policy.Check(Pack(Decode<SchemaComparison>(archived))==Pack(c));
            InsertComparison(s,c);
            if((long)s.One("SELECT changes()")! !=0) ProjectStructureEvents(s,left,right,null,null,0);
        }
        foreach(var observation in backup.Observations??[]) RestoreObservation(s,observation);
    }
}
