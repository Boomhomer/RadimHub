using System.Diagnostics;
using System.Text;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

internal static partial class HistoryChecks
{
    private static void CheckCauses(SemanticField field,HistoryValueChange change)
    {
        That(change is {State:HistoryValueState.NewlyAvailable,Cause:HistoryValueCause.Source},
            "observed empty to nonempty is a source change with matching mapping");
        HistoryValueCause Cause(HistoryValueSide before,bool sameMap=true,bool sameSource=false)=>
            HistoricalValues.Cause(field,HistoryValueState.NewlyAvailable,sameSource,sameMap,before,change.After,true,false);
        That(Cause(change.Before with {Original=[],OriginalCoverage=QualityValueCoverage.Missing})==HistoryValueCause.Source,
            "documented absence also supplies complete evidence");
        That(HistoricalValues.Cause(field,HistoryValueState.NoLongerAvailable,false,true,change.After,change.Before,true,false)
            ==HistoryValueCause.Source,"nonempty to documented empty is also a source change");
        foreach(var flag in new[]{QualityValueCoverage.Truncated,QualityValueCoverage.Omitted,QualityValueCoverage.Unknown})
            That(Cause(change.Before with {OriginalCoverage=QualityValueCoverage.Empty|flag})==HistoryValueCause.Uncertain,
                "empty flag cannot hide incomplete evidence: "+flag);
        That(Cause(change.Before,false)==HistoryValueCause.Both && Cause(change.Before,false,true)==HistoryValueCause.Interpretation,
            "simultaneous mapping change is not classified as source-only");
        That(HistoricalValues.Cause(field,HistoryValueState.NewlyAvailable,false,false,change.Before,change.After,false,false)
            ==HistoryValueCause.Uncertain,"changed selector does not prove that raw values have the same meaning");
    }

    internal static async Task Values(string root,WorkerClient worker)
    {
        var f=new Fixture(root,worker);
        Guid price=f.Id("purchase_price"),qty=f.Id("stock"),name=f.Id("name"),height=f.Id("net_height"),availability=f.Id("availability"),gallery=f.Id("gallery");
        var options=new HistoryValueOptions([price,qty,name,height,availability,gallery],Price:new(AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks"));
        const string extra="<c>CZK</c><q>2</q><p>10</p><a>Skladem</a><h>50 cm</h><pic>jeden.png</pic><pic>dva.png</pic>";
        var first=await f.Add(Xml(Item("001","První","<c>CZK</c><q>0</q><p>0</p><a>Na dotaz</a><h>850 mm</h><pic>a.png</pic>"),Item("002","Druhý",extra)));
        await f.Acquire(Xml(Item("001","Akvizice bez indexu",extra)));
        var second=await f.Add(Xml(Item("001","Druhé jméno","<c>CZK</c><q>10</q><p>20.00</p><a>Skladem</a><h>85 cm</h><pic>b.png</pic><pic>c.png</pic>"),
            Item("002","Druhý","<c>CZK</c><p>4</p><a>Skladem</a><h>50 cm</h><pic>dva.png</pic><pic>jeden.png</pic>")),reuse:true);
        var request=f.Pair(first,second) with {Values=options};
        await using(var run=f.Catalog.CompareHistory(request))
        {
            var row=run.ReadPage(new(Identity:"001",ChangesOnly:true)).Rows.Single();
            var detail=run.ReadChanges(row.Cursor).ToDictionary(x=>x.Field);
            That(detail[price] is {State:HistoryValueState.Changed,Direction:1,AbsoluteDifference:"20",RelativePercent:null,Conditional:true,
                    Cause:HistoryValueCause.Source} && detail[price].After.PriceBasis!.SequenceEqual(["CZK","netto","1 ks"]),
                "price increase from zero, exact delta and conditional basis");
            That(detail[qty] is {Direction:1,AbsoluteDifference:"10",RelativePercent:null,Cause:HistoryValueCause.Source} &&
                detail[qty].Before.Interpreted.SequenceEqual(["0"]),"zero stock is observed and relative difference stays undefined");
            That(detail[height] is {State:HistoryValueState.Equal,Conditional:false} && detail[height].After.Units.Single()?.SourceUnit=="cm",
                "50 cm and millimeter observations use their indexed proof, decimal equality across units");
            That(detail[name].Cause==HistoryValueCause.Source && detail[availability].State==HistoryValueState.Changed &&
                detail[gallery].State==HistoryValueState.Changed,"text and multivalued facts use existing semantic fields");
            var row2=run.ReadPage(new(Identity:"002")).Rows.Single();
            var facts=run.ReadChanges(row2.Cursor).ToDictionary(x=>x.Field);
            That(facts[price] is {Direction:-1,AbsoluteDifference:"6",RelativePercent:"60"} &&
                facts[qty] is {State:HistoryValueState.NoLongerAvailable,Cause:HistoryValueCause.Source},"price decline and missing stock");
            var record=detail[qty].Before.Record!;
            That(run.RecordNavigation().ReadHistoryRecordKey(record,f.Id("gtin"))=="001","safe handoff retains original leading zeros");
        }
        await using(var compare=f.Catalog.CompareHistory(request with {Values=options with {AsSet=true,AbsoluteTolerance=10}}))
        {
            var row=compare.ReadPage(new(Identity:"002")).Rows.Single();
            var detail=compare.ReadChanges(row.Cursor).ToDictionary(x=>x.Field);
            That(detail[gallery].State==HistoryValueState.Equal && detail[price] is {State:HistoryValueState.Changed,WithinTolerance:true},
                "set comparison and exact tolerance are delegated to common rules");
        }
        var currency=f.Id("currency");
        var priceField=f.Catalog.ReadSemanticSchema().Fields.Single(x=>x.Id==price);
        var tax=Guid.NewGuid();
        var oldSource=new ComparisonSource(Guid.NewGuid(),"",null,ComparisonCoverage.Complete,
            new Dictionary<Guid,ComparisonFieldCoverage>{{price,ComparisonFieldCoverage.Indexed},{tax,ComparisonFieldCoverage.Indexed},
                {currency,ComparisonFieldCoverage.Indexed}},false,false,false,1,1,Exhausted:true);
        var newSource=oldSource with {Feed=Guid.NewGuid()};
        ComparisonPayload Money(string basis)=>new([],new()
            {{price,new(){Interpreted=["10"]}},{currency,new(){Interpreted=["CZK"]}},{tax,new(){Interpreted=[basis]}}});
        var taxChange=ComparisonRules.Compare(priceField,new(new(),[],[price],oldSource.Feed,
            Price:new(Currency:currency,TaxBasis:tax,AssumeQuantityBasis:"1 ks")),[oldSource,newSource],[1,1],[Money("netto"),Money("brutto")]);
        That(taxChange.State==ComparisonValueState.Incomparable,"tax changes break comparability");
        var absent=await f.Add(Xml(Item("002","Druhý",extra)),reuse:true);
        var third=await f.Add(Xml(Item("001","Návrat",extra.Replace("CZK","EUR",StringComparison.Ordinal)),Item("002","Druhý",extra)),reuse:true);
        await using(var run=f.Catalog.CompareHistory(f.Pair(second,third) with {Values=options}))
        {
            var prices=run.ReadChanges(run.ReadPage(new(Identity:"001")).Rows.Single().Cursor).Single(x=>x.Field==price);
            That(prices is {State:HistoryValueState.Incomparable,AbsoluteDifference:null} && prices.After.Cell.Diagnostic=="PriceMismatch",
                "currency change is incomparable");
        }
        string bare=extra.Replace("50 cm","50",StringComparison.Ordinal);
        var overwritten=await f.Add(Xml(Item("001","Návrat",bare.Replace("<h>50","<h>850",StringComparison.Ordinal)),Item("002","Druhý",bare)),heightUnit:"cm");
        var corrected=await f.Build(overwritten.AcquisitionId!.Value,heightUnit:"mm");
        await using(var comparison=f.Catalog.CompareHistory(f.Pair(overwritten,corrected) with {Values=options}))
        {
            var row=comparison.ReadPage(new(Identity:"001",ChangesOnly:true)).Rows.Single();
            var change=comparison.ReadChanges(row.Cursor).Single(x=>x.Field==height);
            That(change is {Cause:HistoryValueCause.Interpretation,Conditional:true} &&
                change.Before.Original.SequenceEqual(change.After.Original) && change.Before.Generation.Id==overwritten.GenerationId,
                "same acquisition with fixed centimeters corrected to millimeters is interpretation, not a source change");
            var imported=await f.Add(Xml(Item("001","Hodnota zdroje",bare.Replace("<h>50","<h>90",StringComparison.Ordinal)),Item("002","Druhý",bare)),heightUnit:"cm");
            await using var both=f.Catalog.CompareHistory(f.Pair(corrected,imported) with {Values=options});
            That(both.ReadChanges(both.ReadPage(new(Identity:"001")).Rows.Single().Cursor).Single(x=>x.Field==height).Cause==HistoryValueCause.Both,
                "a new raw value plus a new unit mapping is separate evidence");
            That(comparison.RecordNavigation().Generations.Contains(corrected),"activation leaves both historical details usable");
        }
        var timelineRequest=new HistoryTimelineRequest([f.Feed],new([f.Id("gtin")]),["001"],null,null,options);
        await using(var history=f.Catalog.OpenHistoryTimeline(timelineRequest))
        {
            var points=history.Points.ToArray();
            That(points.Length==7 && points[1].Presence==HistoryPresence.NoIndex &&
                points.Single(p=>p.Acquisition==absent.AcquisitionId).Presence==HistoryPresence.Absent &&
                points.Single(p=>p.Acquisition==overwritten.AcquisitionId) is {Alternatives:1,Generation:{} picked} && picked.Id==corrected.GenerationId,
                "acquisitions are chronological, missing index is a gap and reindex is one observation");
            var known=history.Series.Single();
            That(known.FirstKnown==points[0].Acquired && known.LastKnown==points[^1].Acquired && known.Returns.Count==1 &&
                known.FirstAbsenceAfterPresence==points.Single(p=>p.Acquisition==absent.AcquisitionId).Acquired,"confirmed absence and return are distinguished from gaps");
            var pricePoints=points.SelectMany(p=>p.Values.Where(x=>x.Field==price)).ToArray();
            That(pricePoints[0].Number==0 && pricePoints[0].Segment!=pricePoints[1].Segment &&
                pricePoints.Any(v=>v.Basis!.StartsWith("EUR",StringComparison.Ordinal)),"zero value and gap split the price segments");
            That(history.Ranges.Where(p=>p.Field==price).All(p=>p.Conditional) && history.RecordNavigation().Generations.Contains(first),
                "timeline price assumptions remain labeled and original generation stays pinned");
        }
        f.Catalog.DeleteGeneration(first.GenerationId);
        await using(var history=f.Catalog.OpenHistoryTimeline(timelineRequest))
            That(history.Points[0].Presence==HistoryPresence.Deleted && history.Points[0].Values.Count==0,"deleted index is a distinct gap");
        var duplicate=await f.Add(Xml(Item("001","Duplikát",bare),Item("001","Další kopie",bare)),heightUnit:"mm");
        await using(var history=f.Catalog.OpenHistoryTimeline(timelineRequest))
            That(history.Points.Single(p=>p.Generation?.Id==duplicate.GenerationId) is {Presence:HistoryPresence.Ambiguous,Values.Count:0},
                "ambiguous point has no representative");
        var supplier2=new Fixture(Path.Combine(root,"supplier2"),worker,f.Catalog);
        await supplier2.Add(Xml(Item("001","Samostatná řada",extra)));
        await using(var separate=f.Catalog.OpenHistoryTimeline(timelineRequest with {Feeds=[f.Feed,supplier2.Feed]}))
            That(separate.Series.Count==2 && separate.Ranges.Any(r=>r.Feed==supplier2.Feed && r.Minimum==10 && r.Field==price) &&
                separate.Points.Count(p=>p.Feed==supplier2.Feed)==1,"supplier histories never merge");
        f.Catalog.Use(s=>
        {
            s.Exec("""
                UPDATE IndexedValues SET unit=json_remove(unit,'$.Conversion.InterpretationVersion')
                WHERE interpreted=1 AND field=$p0 AND g=(SELECT g FROM FeedGenerations WHERE id=$p1)
                """,height.ToString(),corrected.GenerationId.ToString());
            return true;
        });
        await using(var oldProof=f.Catalog.CompareHistory(f.Pair(overwritten,corrected) with {Values=options}))
            That(oldProof.ReadChanges(oldProof.ReadPage(new(Identity:"001")).Rows.Single().Cursor).Single(x=>x.Field==height)
                is {State:HistoryValueState.Incomparable,After.Cell.Diagnostic:"HistoricalUnit"},"undocumented historical unit excluded by default");
        await using(var optIn=f.Catalog.CompareHistory(f.Pair(overwritten,corrected) with {Values=options with {AllowHistoricalUnits=true}}))
            That(optIn.ReadChanges(optIn.ReadPage(new(Identity:"001")).Rows.Single().Cursor).Single(x=>x.Field==height)
                is {State:HistoryValueState.Changed,Conditional:true},"historical unit opt-in propagates its certainty");
        var incomplete=await f.Add(Xml(Item("001","Galerie",bare+string.Concat(Enumerable.Range(1,33).Select(i=>$"<pic>{i}.png</pic>")))),heightUnit:"mm");
        await using(var limits=f.Catalog.CompareHistory(f.Pair(corrected,incomplete) with {Values=options with {AllowHistoricalUnits=true}}))
            That(limits.ReadChanges(limits.ReadPage(new(Identity:"001")).Rows.Single().Cursor).Single(x=>x.Field==gallery)
                is {State:HistoryValueState.Incomplete},"truncated multivalued evidence stays incomplete");
        That((long)f.Catalog.Use(s=>s.One("SELECT count(*) FROM GenerationPins"),false)! == 0,"timeline releases exact pins");
        Console.WriteLine("PASS G3.3 historical values, prices, stock, ordered and set values, normalization, mapping causes, exact detail and acquisition timeline");
    }

    private sealed class Progress(Action<ComparisonStage> callback) : IProgress<ComparisonStage>
    {
        public void Report(ComparisonStage value)=>callback(value);
    }

    internal static async Task Measure(string root,WorkerClient worker)
    {
        const int perGeneration=1200;
        var f=new Fixture(root,worker);
        var versions=new List<GenerationIdentity>();
        long xmlBytes=0;
        for(int generation=0;generation<4;generation++)
        {
            var xml=new StringBuilder("<feed>");
            for(int i=0;i<perGeneration;i++)
            {
                int id=generation*90+i-(i>0 && i%351==0?1:0);
                xml.Append(Item(id.ToString("D8"),$"Výrobek {id}",$"<p>{1+(id+generation)%55}</p><c>CZK</c><q>{(id+generation)%12}</q>"));
            }
            string input=xml.Append("</feed>").ToString();
            xmlBytes+=Encoding.UTF8.GetByteCount(input);
            versions.Add(await f.Add(input,reuse:generation>0));
        }
        var options=new HistoryValueOptions([f.Id("name"),f.Id("stock"),f.Id("purchase_price")],
            Price:new(AssumeTaxBasis:"netto",AssumeQuantityBasis:"1 ks"));
        var request=f.Pair(versions[2],versions[3]) with {Values=options};
        var timelineRequest=new HistoryTimelineRequest([f.Feed],request.Identity,["00000500"],null,null,options);
        GC.Collect();
        using var process=Process.GetCurrentProcess();
        process.Refresh();
        long baseline=process.WorkingSet64,peak=baseline;
        using var stopSampling=new CancellationTokenSource();
        var monitor=Task.Run(async ()=>
        {
            using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(15));
            try {while(await timer.WaitForNextTickAsync(stopSampling.Token)) {process.Refresh();peak=Math.Max(peak,process.WorkingSet64);}}
            catch(OperationCanceledException) when(stopSampling.IsCancellationRequested) { }
        });
        var watch=Stopwatch.StartNew();
        await using var run=f.Catalog.CompareHistory(request);
        var elapsed=watch.Elapsed;
        watch.Restart();var first=run.ReadPage(new(ChangesOnly:true));var firstTime=watch.Elapsed;
        watch.Restart();var second=run.ReadPage(new(ChangesOnly:true),first.Next);var secondTime=watch.Elapsed;
        watch.Restart();await using var timeline=f.Catalog.OpenHistoryTimeline(timelineRequest);var timelineTime=watch.Elapsed;
        await stopSampling.CancelAsync();await monitor;
        That(run.Summary is {BeforeRecords:perGeneration,AfterRecords:perGeneration,Added:>0,Removed:>0,Ambiguous:>0,InputLimit:null,ResultLimit:null}
            && first.Next!=null && second.Rows.Count==48 && timeline.Points.Count==4 &&
            timeline.Points.All(p=>p.Presence==HistoryPresence.Present),"representative comparison and targeted timeline finished");
        using var cancel=new CancellationTokenSource();
        long stopped=0;
        try
        {
            await using var pending=HistorySession.Run(f.Catalog,request,null,cancel.Token,new(SqlStep:stage=>
            {
                if(stage!=ComparisonStage.Values || cancel.IsCancellationRequested) return;
                stopped=Stopwatch.GetTimestamp();cancel.Cancel();
            }));
            throw new InvalidOperationException("Expected measured cancellation");
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested) { }
        Console.WriteLine(FormattableString.Invariant($"HISTORY_PERF generations=4 records_per_generation={perGeneration} compared={run.Summary.BeforeRecords+run.Summary.AfterRecords} xml_bytes={xmlBytes} fields={options.Fields.Length} histories={timeline.Points.Count} duplicates={run.Summary.Ambiguous} added={run.Summary.Added} removed={run.Summary.Removed} compare_ms={elapsed.TotalMilliseconds:F2} first_page_ms={firstTime.TotalMilliseconds:F2} next_page_ms={secondTime.TotalMilliseconds:F2} timeline_ms={timelineTime.TotalMilliseconds:F2} working_set_baseline={baseline} working_set_peak={peak} temp_bytes={run.TemporaryBytes} cancel_ms={Stopwatch.GetElapsedTime(stopped).TotalMilliseconds:F2}"));
    }
}
