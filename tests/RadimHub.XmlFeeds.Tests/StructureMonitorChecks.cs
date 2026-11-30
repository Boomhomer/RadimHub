using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

internal static class StructureMonitorChecks
{
    private static void Verify(bool condition,string reason)
    {
        if(!condition) throw new InvalidDataException(reason);
    }

    internal static async Task Run(string root,WorkerClient worker)
    {
        var catalog=new FeedCatalog(Path.Combine(root,"catalog"));
        catalog.SetProductSchema(true);
        var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
        var group=new FeedGroup(Guid.NewGuid(),"Syntetické zdroje");
        catalog.SaveGroup(group);
        var main=NewFeed("Světla","main.xml",[group.Id]);
        var history=NewFeed("Pozdní historie","history.xml",[]);
        var failing=NewFeed("Chyba po profilování","failure.xml",[]);
        var acquirer=new FeedAcquirer(catalog,worker);
        var mapper=new FeedMapping(catalog,worker);
        var index=new FeedIndex(catalog,worker);

        string Xml(bool changed=false,bool move=false,string ns="urn:radim:old",string prefix="p",string price="100")
        {
            var container=move?"entry":"row";
            return $"<shop xmlns:{prefix}='{ns}'>"+string.Concat(Enumerable.Range(0,10).Select(i=>
                $"<{container}><id>{i:000}</id>"+(changed?"<salePrice>120</salePrice>":$"<price>{price}</price><optional>značka</optional>")+
                (changed?"<height>850</height>":"<height unit='mm'>850</height>")+
                (!changed || i<5?"<sometimes>1</sometimes>":"")+
                $"<{prefix}:tag {(changed?"current":"prior")}='x'>kód</{prefix}:tag><options><value>1</value>"+
                (changed?"<value>2</value>":"")+$"</options></{container}>"))+"</shop>";
        }

        var baseline=await Acquire(main,Xml());
        var first=await Profile(main,baseline);
        Verify(Summary(main).Differences==0,"first observation must not announce itself");
        string record=first.Paths.Single(p=>p.Path.LocalName=="row").Path.Canonical;
        var plan=new MappingPlan(record,new(),[
            Bind("gtin","id",true),Bind("purchase_price","price",true),Bind("brand","optional",false),
            Bind("net_height","height",false,new(new(PhysicalQuantity.Length,"m"),[new(UnitSourceKind.ValueContext,"@unit")]))]);
        Guid[] keys=[schema["gtin"].Id];
        var draft=catalog.SaveEditorDraft(main.Id,null,plan,keys);
        var proof=await mapper.PreviewEditorAsync(main.Id,baseline.AcquisitionId!.Value,first.Id,plan,keys,[1]);
        var revision=catalog.ConfirmEditorDraft(draft.RevisionId,baseline.AcquisitionId.Value,first.Id,proof.Proof!);
        var definition=new IndexDefinition(IndexMode.Semantic,RevisionId:revision.RevisionId,KeyFields:keys);
        var ready=await index.BuildAsync(main.Id,definition);
        catalog.ObserveGeneration(ready.Identity.GenerationId);
        catalog.ActivateGeneration(ready.Identity,null);
        catalog.SaveUpdatePolicy(main.Id,new(definition));
        var proposed=catalog.SaveEditorDraft(main.Id,revision.RevisionId,plan,keys);
        var second=await Acquire(main,Xml());
        await Profile(main,second);
        Verify(catalog.Observations(main.Id).Count==2 && Summary(main).Differences==0,
            "cached structure on a different acquisition must be observed without an event");
        var unchanged=await new UpdateRunner(catalog,worker).Run(Guid.NewGuid(),Guid.NewGuid(),main.Id,UpdateOperation.IfChanged,_=>{},default);
        Verify(unchanged.State==UpdateState.Unchanged && Summary(main).Differences==0,"unchanged content path does not notify");
        await Profile(main,await Acquire(main,Xml(prefix:"q",price:"120")));
        Verify(Summary(main).Differences==0,"prefix and scalar value changes are neutral");

        await File.WriteAllTextAsync(main.Sources[0].Location,Xml(changed:true,ns:"urn:radim:new"));
        var review=await new UpdateRunner(catalog,worker).Run(Guid.NewGuid(),Guid.NewGuid(),main.Id,UpdateOperation.IfChanged,_=>{},default);
        Verify(review.State==UpdateState.Review && review.Profile!=null && catalog.ActiveGeneration(main.Id)==ready.Identity.GenerationId,
            "incompatible semantic build preserves previous index and profiles the verified Review acquisition");
        var recent=Rows(main);
        var missing=Get(recent,StructureChangeKind.ElementRemoved,"price");
        var added=Get(recent,StructureChangeKind.ElementAdded,"salePrice");
        var optional=Get(recent,StructureChangeKind.ElementRemoved,"optional");
        var units=Get(recent,StructureChangeKind.AttributeRemoved,"unit");
        Verify(missing.Importance==StructureImportance.Critical && missing.Impact.HasFlag(StructureImpact.Required) &&
            added.Importance==StructureImportance.Information && added.Impact==StructureImpact.Unmapped &&
            optional.Importance==StructureImportance.Warning && optional.Impact.HasFlag(StructureImpact.Optional) &&
            units.Importance==StructureImportance.Warning && units.Impact.HasFlag(StructureImpact.UnitContext),
            "critical required removal, informational unmapped addition, optional and unit-context removal");
        Verify(recent.Any(e=>e.Kind==StructureChangeKind.Namespace) && recent.Any(e=>e.Kind==StructureChangeKind.AttributeAdded) &&
            Get(recent,StructureChangeKind.Multiplicity,"value").Cardinality is {PreviousMaximum:1,CurrentMaximum:2} &&
            recent.Any(e=>e.Kind==StructureChangeKind.Coverage && IsPath(e.After,"sometimes")) &&
            recent.Any(e=>e.Kind==StructureChangeKind.PossibleRename && IsPath(e.Before,"price") && IsPath(e.After,"salePrice")) &&
            catalog.LoadRevision(revision.RevisionId).Plan.Fields.Single(f=>f.FieldId==schema["purchase_price"].Id).Selector=="price",
            "namespace, added attribute, cardinality and conservative hint with unchanged mapping");
        var detail=catalog.ReadStructureEvent(missing.Id)!;
        var impact=detail.Revisions.Single(r=>r.Revision==revision.RevisionId);
        Verify(detail is {SnapshotAvailable:true,UpdateState:"Review",Compatibility:false} &&
            detail.CurrentObservation?.Acquisition==review.Acquisition && detail.PreviousObservation!=null &&
            impact.Role.HasFlag(StructureRevisionRole.ActiveIndex|StructureRevisionRole.UpdatePolicy|StructureRevisionRole.LatestConfirmed) &&
            impact.Fields.Contains(schema["purchase_price"].Id) && detail.Revisions.Any(r=>r.Revision==proposed.RevisionId && r.Role.HasFlag(StructureRevisionRole.Draft)),
            "exact acquisitions, mapping roles, field, Review and proof");

        var query=new StructureMonitorQuery(new([failing.Id],[group.Id]),Importance:StructureImportance.Critical,
            Kind:StructureChangeKind.ElementRemoved,Impact:StructureImpact.Required,CanonicalPath:"5:price");
        var filtered=catalog.ReadStructureEvents(query,size:1);
        Verify(filtered.Rows.Single().Id==missing.Id && filtered.Next==null &&
            catalog.ReadStructureMonitorSummary(query) is {Feeds:1,Observations:1,Differences:1,Unreviewed:1,Critical:1},
            "global combined group/filter and summary");
        var page1=catalog.ReadStructureEvents(new(new([main.Id])),size:2);
        var page2=catalog.ReadStructureEvents(new(new([main.Id])),page1.Next,size:2);
        Verify(page1.Next!=null && page2.Rows.Count==2 && !page1.Rows.Select(e=>e.Id).Intersect(page2.Rows.Select(e=>e.Id)).Any(),
            "stable cursor without overlap for identical observation date");
        Verify(catalog.ReadStructureEvents(query with {From=missing.ObservedAt,To=missing.ObservedAt}).Rows.Count==1 &&
            catalog.ReadStructureEvents(query with {From=missing.ObservedAt!.Value.AddTicks(1)}).Rows.Count==0,
            "date boundaries");

        Verify(catalog.MarkStructureEvents([missing.Id],true)==1 && catalog.MarkStructureEvents([missing.Id],true)==0,
            "transactional and idempotent review");
        var reopened=new FeedCatalog(catalog.Root);
        Verify(reopened.ReadStructureEvent(missing.Id)?.Event.ReviewedAt!=null &&
            reopened.ReadStructureEvents(query).Rows.Count==0 &&
            reopened.ReadStructureEvents(query with {Review=StructureReviewFilter.Reviewed}).Rows.Single().Id==missing.Id,
            "review survives reopen and filters");
        Verify(reopened.ReadLibrary(includeStructureAlerts:true).Feeds.Single(f=>f.Id==main.Id).StructureAlert?.Unreviewed==
            Summary(main).Unreviewed && reopened.ReadOverview().Structure!.Unreviewed==Summary(main).Unreviewed,
            "library and overview indexed unread totals");
        Verify(reopened.MarkStructureEvents([missing.Id],false)==1 && reopened.ReadStructureEvent(missing.Id)?.Event.ReviewedAt==null,
            "reopen one");
        int marked=reopened.MarkStructureObservation(missing.Id,true);
        Verify(marked==recent.Length && Summary(main).Unreviewed==0,"mark exact transition as a group");
        catalog.SaveFeed(main with {Name="Přejmenovaný feed"});
        Verify(catalog.ReadStructureEvent(missing.Id) is {Event.FeedName:"Přejmenovaný feed",Event.ReviewedAt:not null},
            "feed rename preserves identity and review");

        var returned=await Acquire(main,Xml());
        await Profile(main,returned);
        var returnedRow=Rows(main).First(e=>e.Acquisition==returned.AcquisitionId && e.Kind==StructureChangeKind.ElementAdded && IsPath(e.After,"price"));
        var timeline=catalog.ReadStructureEvent(returnedRow.Id)!.History.Single();
        Verify(returnedRow.ReviewedAt==null && timeline is {First:not null,Last:not null,FirstAbsentAfterPresence:not null,Returned:not null} &&
            timeline.Returned!.Acquisition==returned.AcquisitionId,"return creates unread event and recorded path chronology");
        var moved=await Acquire(main,Xml(move:true));
        await Profile(main,moved);
        Verify(Rows(main).Any(e=>e.Acquisition==moved.AcquisitionId && e.Impact.HasFlag(StructureImpact.RecordPath) &&
            e.Importance==StructureImportance.Critical) && Rows(main).Any(e=>e.Acquisition==moved.AcquisitionId &&
            e.Impact.HasFlag(StructureImpact.Identity) && e.Importance==StructureImportance.Critical),"record path and identity dependency changes");

        const string a="<root><row><a>1</a></row></root>", b="<root><row><a>1</a><b>2</b></row></root>",
            c="<root><row><a>1</a><b>2</b><c>3</c></row></root>";
        var oldest=await Acquire(history,a);
        await Profile(history,oldest);
        var late=await Acquire(history,b);
        var newest=await Acquire(history,c);
        await Profile(history,newest);
        var provisional=Get(Rows(history),StructureChangeKind.ElementAdded,"c");
        catalog.MarkStructureEvents([provisional.Id],true);
        await Profile(history,late);
        var corrected=Get(Rows(history),StructureChangeKind.ElementAdded,"c");
        Verify(corrected.Id!=provisional.Id && corrected.PreviousAcquisition==late.AcquisitionId &&
            corrected.Acquisition==newest.AcquisitionId && corrected.ReviewedAt==null &&
            catalog.ReadStructureEvent(provisional.Id)==null,"late observation replaces edge without copying review");
        await Profile(history,late);
        Verify(Get(Rows(history),StructureChangeKind.ElementAdded,"c").Id==corrected.Id &&
            Rows(history).Count(e=>IsPath(e.After,"b"))==1,"replay idempotent");

        await Profile(failing,await Acquire(failing,a));
        await File.WriteAllTextAsync(failing.Sources[0].Location,b);
        var failed=await new UpdateRunner(catalog,worker).Run(Guid.NewGuid(),Guid.NewGuid(),failing.Id,UpdateOperation.IfChanged,
            step=>{if(step.Stage=="Activation") throw new IOException("fixture");},default);
        Verify(failed is {State:UpdateState.Failed,Profile:not null} && Rows(failing).Any(e=>e.Acquisition==failed.Acquisition) &&
            catalog.ActiveGeneration(failing.Id)==null,"successful observation survives later update error");
        int known=Rows(failing).Length;
        await File.WriteAllTextAsync(failing.Sources[0].Location,"<root><invalid>");
        var invalid=await new UpdateRunner(catalog,worker).Run(Guid.NewGuid(),Guid.NewGuid(),failing.Id,UpdateOperation.IfChanged,_=>{},default);
        Verify(invalid.State!=UpdateState.Current && Rows(failing).Length==known,"invalid XML never produces a structural observation");

        var previous=Rows(history).Select(e=>e.Id).ToHashSet();
        catalog.Use(s=>
        {
            var profiles=catalog.History(history.Id).Take(2).ToArray();
            var legacy=SchemaDiff.CompareLegacy(profiles[0],profiles[1],null);
            s.Exec("INSERT INTO StructureComparisons VALUES($p0,$p1,NULL,$p2)",legacy.Previous.ToString(),legacy.Current.ToString(),FeedCatalog.Pack(legacy));
            s.Exec(MappingChecks.DropMonitorTables+"PRAGMA user_version=8");
            return true;
        });
        var migrated=new FeedCatalog(catalog.Root);
        var projected=migrated.ReadStructureEvents(new(new([history.Id]),Review:StructureReviewFilter.All),size:64).Rows;
        Verify(migrated.Use(s=>(long)s.One("PRAGMA user_version")!,false)==9 &&
            projected.Where(e=>e.Acquisition!=null).Select(e=>e.Id).ToHashSet().SetEquals(previous) &&
            projected.Any(e=>e.Acquisition==null && e.ObservedAt==null && e.PreviousAcquisition==null),
            "version 8 projection preserves stable chronology plus undated legacy data");
        Console.WriteLine("PASS G3.1 observation projection, mapping impacts, review and failure integration, chronology, filters, persistence and migration");

        Feed NewFeed(string name,string filename,Guid[] groups)
        {
            var item=new Feed(Guid.NewGuid(),name,[new(Guid.NewGuid(),SourceKind.File,Path.Combine(root,filename))],groups);
            catalog.SaveFeed(item);
            return item;
        }
        async Task<Acquisition> Acquire(Feed feed,string xml)
        {
            await File.WriteAllTextAsync(feed.Sources[0].Location,xml);
            return await acquirer.AcquireAsync(feed.Id);
        }
        Task<StructureSnapshot> Profile(Feed feed,Acquisition entry)=>mapper.ProfileSnapshotAsync(feed.Id,entry.AcquisitionId!.Value);
        StructureMonitorSummary Summary(Feed feed)=>catalog.ReadStructureMonitorSummary(new(new([feed.Id]),Review:StructureReviewFilter.All));
        StructureEvent[] Rows(Feed feed)=>catalog.ReadStructureEvents(new(new([feed.Id]),Review:StructureReviewFilter.All),size:64).Rows.ToArray();
        MappingField Bind(string key,string selector,bool required,UnitNormalization? normalization=null)
        {
            var semantic=schema[key];
            return new(semantic.Id,semantic.Name,selector,semantic.Category,Required:required,Policy:Multiplicity.First,
                Type:semantic.Type,Normalization:normalization);
        }
    }

    private static bool IsPath(string? path,string name)=>path?.EndsWith($":{name.Length}:{name}",StringComparison.Ordinal)==true;
    private static StructureEvent Get(IEnumerable<StructureEvent> rows,StructureChangeKind kind,string name)=>
        rows.First(e=>e.Kind==kind && (IsPath(e.After,name) || IsPath(e.Before,name)));
}
