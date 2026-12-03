using System.Runtime.CompilerServices;
using System.Text.Json;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public static class ExportSources
{
    public static ExportSource Snapshot(string kind,string name,ExportColumn[] columns,ExportRecord[] rows,string? diagnostic=null)
    {
        return new(kind,name,columns,Read,rows.LongLength,diagnostic);
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {foreach(var row in rows){ct.ThrowIfCancellationRequested();yield return row;}await Task.CompletedTask;}
    }

    public static ExportSource Viewer(ViewerDocument document,string recordPath,PathStatistics[] fields,long first=1,long? last=null)
    {
        var total=document.Structure.Single(p=>p.Path.Canonical==recordPath).Occurrences;
        return new("viewer","XML prohlížeč",[new("ordinal","Záznam",ExportCellType.Number),..fields.Select(f=>new ExportColumn(f.Path.Canonical,f.Path.LocalName))],Read,
            Count:Math.Max(0,Math.Min(total,last??total)-first+1));
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {for(long at=first;at<=Math.Min(total,last??total);at+=ViewerDocument.PageSize)
            {var page=document.ReadPage(recordPath,at,(int)Math.Min(ViewerDocument.PageSize,Math.Min(total,last??total)-at+1),ct);
                foreach(var row in page){var values=new Dictionary<string,ExportValue>{["ordinal"]=new(row.Ordinal.ToString(),ExportCellType.Number)};
                    foreach(var field in fields){var items=row.Values.Where(v=>v.Path.Canonical==field.Path.Canonical).ToArray();
                        values[field.Path.Canonical]=new(null,Values:items.Select(v=>v.Text??"").ToArray(),Diagnostic:items.Any(v=>v.Limited)?"LimitedValue":null);}
                    yield return new(row.Ordinal.ToString(),values,row.Limited?"IncompleteRecord":null);}await Task.Yield();}}
    }

    public static ExportSource Search(IndexSearch session,string text,SearchOptions options,Guid[]? projectedFields=null)
    {
        return new("search","Shody vyhledávání",[new("value","Nalezená hodnota"),new("feed","Feed"),new("generation","Generace"),
            new("record","Záznam",ExportCellType.Number),new("path","XML cesta")],Read,
            Diagnostic:"Dostupné shody v připnutých indexech; nejvýše "+options.Maximum+" shod. Nejde o úplný sortiment."+
                (session.HasOmissions?" MappedValuesOmitted.":""));
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {
            var cursor=session.Query(text,options with {PageSize=64});
            do
            {
                var hits=cursor.Next(ct);
                var omissions=session.ValueOmissions(hits.Select(h=>new SearchRecord(h.Identity,h.Ordinal)).Distinct().ToArray(),
                    includeParameterPaths:true,ct).ToLookup(o=>o.Record);
                foreach(var h in hits)
                {
                    var fields=omissions[new(h.Identity,h.Ordinal)];
                    var matched=fields.Where(f=>f.Owner==h.Field && (f.Field==f.Owner || !h.PathOmitted && f.ParameterPath==h.Path))
                        .SelectMany(f=>IndexedValueEvidence.Select(f.Evidence,!session.SearchesInterpreted)).ToArray();
                    var diagnostics=fields.Where(f=>projectedFields?.Contains(f.Owner)==true).Select(f=>
                        $"Field={f.Field}: {IndexedValueEvidence.Diagnostic(f.Evidence)}");
                    yield return new(h.ValueId.ToString(),new Dictionary<string,ExportValue>
                    {
                        ["value"]=new(h.ValueOmitted?null:h.Value) {Omissions=matched},
                        ["feed"]=new(h.Identity.FeedId.ToString()),["generation"]=new(h.Identity.GenerationId.ToString()),
                        ["record"]=new(h.Ordinal.ToString(),ExportCellType.Number),["path"]=new(h.PathOmitted?null:h.Path)
                    },string.Join("; ",diagnostics.Prepend(h.ValueOmitted || h.PathOmitted?"IncompleteHit":null).OfType<string>()));
                }
                await Task.Yield();
            }while(!cursor.IsComplete);
        }
    }

    public static ExportSource Duplicates(QualitySession session,DuplicateKind kind,Guid? feed=null,string? identity=null,Guid? rule=null)
    {
        long omittedKeys=session.Sources.Where(s=>feed==null || s.Feed==feed).Sum(s=>s.OmittedKey);
        string? scope=session.Summary.InputLimit!=null || session.Summary.ResultLimit!=null?"Neúplná analytická relace":null;
        return new("duplicates","Duplicity",[new("identity","Identita"),new("records","Záznamů",ExportCellType.Number),new("feeds","Feedů",ExportCellType.Number)],Read,
            Diagnostic:omittedKeys==0?scope:string.Join("; ",new[]{scope,$"OmittedIdentityKeys={omittedKeys}"}.OfType<string>()));
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {long after=0;while(true){var page=session.Groups(kind,feed,identity,after,64,ct,rule);foreach(var row in page.Rows)yield return new(row.Cursor.ToString(),
                new Dictionary<string,ExportValue>{["identity"]=new(row.Identity),["records"]=new(row.Records.ToString(),ExportCellType.Number),
                    ["feeds"]=new(row.Feeds.ToString(),ExportCellType.Number)},row.Complete?null:"IncompleteIdentityEvidence");
                if(page.Next==null)break;after=page.Next.Value;await Task.Yield();}}
    }

    public static ExportSource Structure(FeedCatalog catalog,StructureMonitorQuery query)
    {
        return new("structure","Strukturální monitoring",[new("feed","Feed"),new("kind","Změna"),new("before","Původní cesta"),new("after","Nová cesta"),new("impact","Dopad")],Read);
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {StructureMonitorCursor? after=null;do{var page=catalog.ReadStructureEvents(query,after,64,ct);foreach(var row in page.Rows)
                yield return new(row.Id.ToString(),new Dictionary<string,ExportValue>{["feed"]=new(row.FeedName),["kind"]=new(row.Kind.ToString()),
                    ["before"]=new(row.Before),["after"]=new(row.After),["impact"]=new(row.Impact.ToString())},row.Uncertain?"UncertainStructureEvidence":null);
                after=page.Next;await Task.Yield();}while(after!=null);}
    }

    public static ExportSource Timeline(HistoryTimeline timeline)
    {
        var rows=timeline.Points.SelectMany(p=>p.Values.Cast<HistoryTimelineValue?>().DefaultIfEmpty(null).Select(v=>new ExportRecord(p.Acquisition+":"+v?.Field,
            new Dictionary<string,ExportValue>{["feed"]=new(p.Feed.ToString()),["time"]=new(p.Acquired.ToString("O"),ExportCellType.DateTime),
                ["field"]=new(v?.Name),["value"]=v==null?new(null):HistorySide(v.Value),
                ["presence"]=new(p.Presence.ToString())},TimelineDiagnostic(p)))).ToArray();
        return Snapshot("timeline","Historie hodnot produktu",[new("feed","Feed"),new("time","Akvizice UTC",ExportCellType.DateTime),
            new("field","Pole"),new("value","Hodnoty"),new("presence","Přítomnost")],rows,timeline.Partial?"Neúplná časová historie":null);
    }
    public static ExportSource Enrichment(EnrichmentSession session,EnrichmentFilter filter=EnrichmentFilter.All,long[]? selected=null,
        EnrichmentRow[]? currentPage=null)
    {
        var headers=session.Headers;var preset=session.Preset;
        var columns=new List<ExportColumn>{new("position","Vstupní řádek",ExportCellType.Number),new("identity","Vstupní identifikátor",Identifier:true),new("status","Stav")};
        if(preset.PreserveInputs) columns.AddRange(headers.Select((h,i)=>new ExportColumn("input:"+i,
            preset.Fields.Any(f=>f.InputMode==EnrichmentInputMode.ReplaceColumn && f.InputColumn==i)?"Původní · "+h:h,
            Identifier:preset.Keys.Any(k=>k.Column==i))));
        columns.AddRange(preset.Fields.Select(f=>{var definition=session.OutputFields.Single(s=>s.Id==f.Field);
            return new ExportColumn(f.Field.ToString(),f.InputMode==EnrichmentInputMode.ReplaceColumn && f.InputColumn is int col?
                headers[col]+" · nahrazený výstup":definition.Name,f.Raw?ExportCellType.Text:definition.Type switch
                {Interpretation.Number=>ExportCellType.Number,Interpretation.Boolean=>ExportCellType.Boolean,_=>ExportCellType.Text},
                Identifier:preset.Keys.Any(k=>k.Field==f.Field) || definition.Key is "gtin" or "mpn" or "sku" or "internal_id" or "taric" or "eprel");}));
        string[] preferredKeys=["gtin","name","brand","mpn","model","product_type","color","taric","origin","vat",
            "net_height","net_width","net_depth","net_weight","gross_height","gross_width","gross_depth","gross_weight",
            "retail_price","short_description","description","image","gallery","product_url","eprel","energy_class"];
        var preferred=new[]{"identity"}.Concat(preferredKeys.Select(k=>session.OutputFields.FirstOrDefault(f=>f.Key==k)?.Id.ToString()).OfType<string>()).ToArray();
        return new("enrichment","Obohacování dat",columns.ToArray(),Read,Diagnostic:session.Limit==null?null:"Neúplná relace: "+session.Limit,PreferredColumns:preferred);
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {
            long after=0;var selection=selected?.ToHashSet();
            while(true)
            {
                ct.ThrowIfCancellationRequested();var page=currentPage==null?session.Page(filter,after,64,ct):new EnrichmentPage(currentPage,null);
                foreach(var row in page.Rows)
                {
                    if(selection!=null && !selection.Contains(row.Position))continue;
                    var values=new Dictionary<string,ExportValue>
                    { ["position"]=new(row.Position.ToString(),ExportCellType.Number),["identity"]=new(row.Identity),["status"]=new(row.Status.ToString()) };
                    for(int i=0;i<headers.Length;i++)values["input:"+i]=new(row.Input[i]);
                    foreach(var cell in row.Cells)
                    {
                        var spec=preset.Fields.Single(f=>f.Field==cell.Field);var source=cell.Selected;
                        string diagnostic=string.Join("; ",new[]{cell.Conflict?"Conflict":null,cell.Conditional?"Conditional":null,
                            !cell.Complete?"IncompleteEvidence":null,cell.Values.Length==0?cell.State.ToString():null,
                            cell.Edit!=EnrichmentEdit.Automatic?cell.Rule:null}.Where(s=>s!=null));
                        values[cell.Field.ToString()]=new(cell.Values.FirstOrDefault(),Values:cell.Values,Original:source?.Original??
                            cell.Contributors?.SelectMany(c=>c.Original).ToArray(),
                            Diagnostic:diagnostic.Length==0?null:diagnostic,Provenance:JsonSerializer.Serialize(new{cell.Field,cell.Rule,cell.Edit,cell.Selected,cell.Contributors}))
                        {
                            Parameters=source?.Cell.Parameters?.Select(p=>new ExportParameter(p,source.Record)).ToArray() ??
                                (cell.Contributors?.Any(c=>c.Cell.Parameters!=null)==true ? cell.Contributors.SelectMany(c=>
                                    (c.Cell.Parameters??[]).Select(p=>new ExportParameter(p,c.Record))).ToArray() : null),
                            Omissions=cell.Omissions,Indexed=cell.State is ComparisonValueState.Missing or ComparisonValueState.Empty
                        };
                        if(spec.InputMode==EnrichmentInputMode.Compare && cell.Input!=null)
                            values[cell.Field.ToString()]=values[cell.Field.ToString()] with {Diagnostic=diagnostic+"; Input="+cell.Input+
                                "; ExactInputTextEqual="+(cell.Values is [var one] && one==cell.Input)};
                    }
                    yield return new(row.Position.ToString(),values,row.Complete?null:"IncompleteIdentityCoverage");
                }
                if(page.Next==null)break;after=page.Next.Value;await Task.Yield();
            }
        }
    }

    public static ExportSource Comparison(ComparisonSession session,ComparisonFilter filter=ComparisonFilter.All,string? identity=null)
    {
        return new("comparison","Porovnání feedů",[new("identity","Identita"),new("name","Název"),new("feeds","Feedů",ExportCellType.Number),
            new("records","Záznamů",ExportCellType.Number),new("differences","Rozdílů",ExportCellType.Number),new("price","Cenové rozpětí")],Read,
            Diagnostic:session.Summary.Limit==null?null:"Neúplná relace: "+session.Summary.Limit);
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {
            string? after=null;do
            {
                var page=session.Page(filter,identity,after,64,ct);
                foreach(var row in page.Rows)yield return new(row.Cursor,new Dictionary<string,ExportValue>
                { ["identity"]=new(row.Identity),["name"]=new(row.Name),["feeds"]=new(row.Feeds.ToString(),ExportCellType.Number),
                    ["records"]=new(row.Records.ToString(),ExportCellType.Number),["differences"]=new(row.Differences.ToString(),ExportCellType.Number),["price"]=new(row.Price) },
                    (row.Incomplete?"Incomplete; ":"")+(row.Conditional?"Conditional; ":"")+(row.Ambiguous?"Ambiguous; ":"")+
                    (row.OmittedValues>0?FormattableString.Invariant($"ValueOmitted={row.OmittedValues}"):""));
                after=page.Next;await Task.Yield();
            }while(after!=null);
        }
    }

    public static ExportSource History(HistorySession session,HistoryFilter filter)
    {
        return new("history","Historie sortimentu a hodnot",
        [new("identity","Identita"),new("state","Změna"),new("before","Záznamů před",ExportCellType.Number),
            new("after","Záznamů po",ExportCellType.Number),new("changes","Změn hodnot",ExportCellType.Number)],Read,
        Diagnostic:session.Summary.LowerBound?"Neúplná evidence: "+JsonSerializer.Serialize(session.Summary.Evidence):null);
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {
            string? after=null;do {var page=session.ReadPage(filter,after,64,ct);foreach(var row in page.Rows)
                yield return new(row.Cursor,new Dictionary<string,ExportValue>{["identity"]=new(row.Identity),["state"]=new(row.State.ToString()),
                    ["before"]=new(row.Before.ToString(),ExportCellType.Number),["after"]=new(row.After.ToString(),ExportCellType.Number),
                    ["changes"]=new(row.ValueChanges.ToString(),ExportCellType.Number)},(row.Complete?"":"Incomplete; ")+(row.Conditional?"Conditional":""));
                after=page.Next;await Task.Yield();}while(after!=null);
        }
    }

    public static ExportSource HistoryValues(HistorySession session,HistoryFilter filter)
    {
        return new("history-values","Historické změny hodnot",[new("identity","Identita"),new("field","Pole"),new("before","Původní hodnota"),
            new("after","Nová hodnota"),new("state","Stav"),new("cause","Příčina"),new("difference","Absolutní rozdíl",ExportCellType.Number)],Read,
            Diagnostic:session.Summary.LowerBound?"Neúplná evidence: "+JsonSerializer.Serialize(session.Summary.Evidence):null);
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {
            string? after=null;do {var page=session.ReadPage(filter,after,64,ct);foreach(var row in page.Rows)
                foreach(var change in session.ReadChanges(row.Cursor,ct).Where(change=>
                    (!filter.ChangesOnly || change.Changed) && (!filter.UncertainOnly || change.Uncertain)))
                    yield return new(row.Cursor+":"+change.Field,
                    new Dictionary<string,ExportValue>{["identity"]=new(row.Identity),["field"]=new(change.Name),
                        ["before"]=HistorySide(change.Before),
                        ["after"]=HistorySide(change.After),
                        ["state"]=new(change.State.ToString()),["cause"]=new(change.Cause.ToString()),["difference"]=new(change.AbsoluteDifference,ExportCellType.Number)},
                    string.Join(" · ",new[]{!row.Complete?"IncompleteIdentityEvidence":null,change.Conditional?"Conditional":null,
                        change.Uncertain?"UncertainEvidence":null,"ChangeState="+change.State,"Cause="+change.Cause}.OfType<string>()));
                after=page.Next;await Task.Yield();}while(after!=null);
        }
    }

    private static ExportValue HistorySide(HistoryValueSide side)=>new(null,Values:side.Interpreted,Original:side.Original,
        Diagnostic:HistorySideDiagnostic(side,false),Provenance:JsonSerializer.Serialize(side),OriginalDiagnostic:HistorySideDiagnostic(side,true))
        { Parameters=side.Cell.Parameters?.Select(p=>new ExportParameter(p,side.Record)).ToArray(),
            Omissions=side.Omissions,OriginalOmissions=IndexedValueEvidence.Select(side.Omissions,true),
            Indexed=side.Coverage==QualityFieldCoverage.Indexed && side.Record!=null &&
                side.Cell.State is ComparisonValueState.Missing or ComparisonValueState.Empty };

    private static string HistorySideDiagnostic(HistoryValueSide side,bool raw)
    {
        var coverage=raw?side.OriginalCoverage:side.InterpretedCoverage;
        var values=raw?side.Original:side.Interpreted;
        if(side.Coverage!=QualityFieldCoverage.Indexed || side.Record==null) coverage|=QualityValueCoverage.Unknown;
        else if((coverage&(QualityValueCoverage.Truncated|QualityValueCoverage.Omitted|QualityValueCoverage.Unknown|QualityValueCoverage.IndexOmission))==0)
        {
            if(values.Length==0) coverage|=QualityValueCoverage.Missing;
            else if(values.Any(string.IsNullOrEmpty)) coverage|=QualityValueCoverage.Empty;
        }
        var notes=new List<string>{(raw?"OriginalCoverage=":"InterpretedCoverage=")+coverage,"FieldCoverage="+side.Coverage};
        if(side.Record==null) notes.Add("RecordUnavailableOrAbsent");
        if(side.Cell.State is ComparisonValueState.Ambiguous or ComparisonValueState.Incomparable or ComparisonValueState.Unindexed)
            notes.Add("ComparisonState="+side.Cell.State);
        if(side.Cell.Diagnostic is string diagnostic && (!raw || diagnostic!="Limited")) notes.Add("ComparisonDiagnostic="+diagnostic);
        if(side.Cell.Conditional || side.Cell.ComparisonConditional) notes.Add("Conditional");
        if(side.UnitEvidenceUnavailable) notes.Add("UnitEvidenceUnavailable");
        if(side.Cell.Unit is string unit) notes.Add("Unit="+unit);
        if(side.Units.Any(u=>u!=null)) notes.Add("UnitOrigins="+string.Join(",",side.Units.OfType<UnitProvenance>().Select(u=>u.Origin).Distinct()));
        if(side.PriceBasis is [var currency,var tax,var quantity]) notes.Add($"PriceBasis={currency} / {tax} / {quantity}");
        return string.Join(" · ",notes);
    }

    private static string TimelineDiagnostic(HistoryPoint point)
    {
        string evidence=point.Presence switch
        {
            HistoryPresence.Absent=>"ConfirmedProductAbsence",
            HistoryPresence.NoIndex=>"MissingIndex",
            HistoryPresence.Deleted=>"DeletedGeneration",
            HistoryPresence.Partial=>"UnverifiedObservation",
            HistoryPresence.Ambiguous=>"AmbiguousIdentity",
            HistoryPresence.Incompatible=>"IncompatibleMapping",
            _=>"Present"
        };
        return point.Conditional?evidence+" · Conditional":evidence;
    }

    public static ExportSource Quality(QualitySession session,QualityQuery query)
    {
        return new("quality","Kvalita dat",
        [new("identity","Identita"),new("rule","Pravidlo"),new("certainty","Důkaz"),new("original","Původní"),new("interpreted","Interpretovaná")],Read,
            Diagnostic:session.Summary.InputLimit!=null || session.Summary.ResultLimit!=null || session.Summary.FindingsLowerBound?"Neúplná evidence kvality":null);
        async IAsyncEnumerable<ExportRecord> Read([EnumeratorCancellation]CancellationToken ct)
        {
            long after=0;while(true){var page=session.Findings(query,after,64,ct);foreach(var row in page.Rows)
                yield return new(row.Cursor.ToString(),new Dictionary<string,ExportValue>{["identity"]=new(row.Identity),["rule"]=new(row.RuleName),
                    ["certainty"]=new(row.Certainty.ToString()),["original"]=new(null,Values:row.Original,Diagnostic:row.OriginalCoverage.ToString())
                        {Omissions=row.OriginalOmissions},
                    ["interpreted"]=new(null,Values:row.Interpreted,Diagnostic:row.InterpretedCoverage.ToString()) {Omissions=row.InterpretedOmissions}},
                    row.Certainty.ToString());if(page.Next==null)break;after=page.Next.Value;await Task.Yield();}
        }
    }
}
