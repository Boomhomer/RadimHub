using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginHistoryJourney(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle-=BeginHistoryJourney;
        Control.CheckForIllegalCrossThreadCalls=true;
        var directory=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_G3_HISTORY_EVIDENCE")!);
        try
        {
            var journey=new MappingJourney(app,directory);
            await journey.VerifyHistory(app);
            File.WriteAllText(Path.Combine(directory,"result.json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Tests=journey.Passed,Images=journey.DpiImages
            },new JsonSerializerOptions {WriteIndented=true}));
        }
        catch(Exception error)
        {
            File.WriteAllText(Path.Combine(directory,"failed.txt"),error.ToString());
            Environment.ExitCode=1;
        }
        finally {if(!app.IsDisposed) app.Close();}
    }

    private sealed partial class MappingJourney
    {
        private sealed record HistoryFixture(Guid Old,Guid Before,Guid After,Guid InterpretBefore,Guid InterpretAfter);

        internal async Task VerifyHistory(MainForm app)
        {
            await OpenShell();
            app.ClientSize=new(1536,960);
            var catalog=_scheduler.Catalog;
            var prepared=await SetupHistory(catalog);
            Click(_screen,"NavigateAnalysis");
            SelectTab(_screen,"AnalyticsWorkspaces","Strukturální změny");
            var events=Grid(_screen,"StructureEvents");
            await Until(()=>events.RowCount>0 && Find<Button>(_screen,"StructureApply").Enabled,"history initial monitor loaded");
            Find<TextBox>(_screen,"StructurePathFilter").Text="/shop/row/price";
            Click(_screen,"StructureApply");
            var revisions=Grid(_screen,"StructureRevisions");
            await Until(()=>HasRow(events,3,"Změna namespace URI") &&
                Find<Label>(_screen,"StructureSummary").Text.Contains("Starší přechody 1",StringComparison.Ordinal),"readable path and legacy summary");
            var tracked=events.Rows.Cast<DataGridViewRow>().First(r=>Equals(r.Cells[3].Value,"Změna namespace URI") &&
                !Equals(r.Cells[0].Value,"Nedoloženo"));
            SelectRow(events,tracked.Index);
            SelectTab(_screen,"StructureDetailTabs","Dopad na mapování");
            await Until(()=>revisions.Rows.Cast<DataGridViewRow>().Any(r=>r.Cells[2].Value?.ToString()?.Contains("Povinná vazba",StringComparison.Ordinal)==true &&
                r.Cells[5].Value?.ToString()?.Contains("Povinná vazba",StringComparison.Ordinal)==true),"separate before and after impact");
            await CapturePolish(app,"01-strukturalni-cesta");
            Passed.Add("G3.1 readable path filters globally; observed and legacy totals; separately evaluated impacts on both sides");

            SelectTab(_screen,"AnalyticsWorkspaces","Historie sortimentu");
            await ChooseHistoryPair("HistoryScope",prepared.Before,prepared.After,async dialog=>
            {
                await CapturePolish(dialog,"02-vyber-generaci");
            });
            Click(_screen,"HistoryRun");
            var assortment=Grid(_screen,"HistoryResults");
            await Until(()=>assortment.RowCount==4 && HasRow(assortment,0,"Přidaná") && HasRow(assortment,0,"Odebraná") &&
                Find<Label>(_screen,"HistorySummary").Text.Contains("Zachované 2",StringComparison.Ordinal),"added, removed and retained assortment");
            await CapturePolish(app,"03-sortiment");
            Choose(Find<ComboBox>(_screen,"HistoryState"),"Odebraná");
            Click(_screen,"HistoryFilter");
            await Until(()=>assortment.RowCount==1 && HasRow(assortment,1,"000702"),"global removed filter");
            Select(assortment,1,"000702");
            await CaptureMenu(app,assortment,"03b-nabidka-radku");
            Click(_screen,"HistoryOpenMembers");
            var members=Grid(_screen,"HistoryMembers");
            await Until(()=>HasRow(members,0,"Výchozí") && Available(_screen,"HistoryOpenRecord"),"exact old member");
            await CapturePolish(app,"04-odebrana-identita");
            Check(!members.Columns["generation-id"]!.Visible && members.Columns["side"]!.Visible,"generation id is a hidden technical column");
            SelectRow(members,0);
            await DriveModal(_screen,"HistoryOpenRecord","HistoryRecordWindow",async window=>
            {
                SelectTab(window,"SearchRecordTabs","Zdroj");
                var origin=Find<TextBox>(window,"SearchOriginText");
                await Until(()=>origin.Text.Contains(prepared.Before.ToString(),StringComparison.Ordinal),
                    "old member detail uses selected generation");
                int details=origin.Text.IndexOf("Podrobnosti",StringComparison.Ordinal);
                Check(details>0 && origin.Text.IndexOf(prepared.Before.ToString(),StringComparison.Ordinal)>details &&
                    origin.Text.IndexOf("Získáno",StringComparison.Ordinal)<details,"identifiers sit under Podrobnosti below readable origin");
                await CapturePolish(window,"04b-zdroj-podrobnosti");
                Click(window,"HistoryRecordClose");
            });
            await ChooseHistoryPair("HistoryScope",prepared.Old,prepared.After);
            Choose(Find<ComboBox>(_screen,"HistoryState"),"Nejednoznačná");
            Click(_screen,"HistoryRun");
            await Until(()=>HasRow(assortment,1,"000707") && Available(_screen,"HistoryOpenMembers"),"duplicate historical identity");
            Select(assortment,1,"000707");
            Click(_screen,"HistoryOpenMembers");
            await Until(()=>members.RowCount==2,"all physical members");
            SelectTab(_screen,"HistoryResultTabs","Pokrytí");
            await Until(()=>Grid(_screen,"HistoryCoverage").RowCount==2,"per-generation coverage shown");
            Passed.Add("G3.2 generation picker, global status filter, verified assortment, duplicate members, coverage and pinned prior record");

            SelectTab(_screen,"AnalyticsWorkspaces","Historie hodnot");
            SelectTab(_screen,"HistoryValueModes","Dvě generace");
            await ChooseHistoryPair("HistoryValueScope",prepared.Before,prepared.After,dialog=>
            {
                ConfigureValueOptions(dialog,"HistoryInventoryTabs","HistoryPair");
                return Task.CompletedTask;
            });
            Click(_screen,"HistoryValueRun");
            var valueRows=Grid(_screen,"HistoryValueResults");
            await Until(()=>HasRow(valueRows,1,"000701") && Available(_screen,"HistoryValueOpenMembers"),"independent historical value session");
            Select(valueRows,1,"000701");
            Click(_screen,"HistoryValueOpenMembers");
            var values=Grid(_screen,"HistoryValueChanges");
            await Until(()=>HasRow(values,0,"Nákupní cena") && HasRow(values,0,"Skladové množství") && Available(_screen,"HistoryValueDetail"),
                "price and stock rows in historical change detail");
            var price=Select(values,0,"Nákupní cena");
            Check(Equals(price.Cells[1].Value,"120") && Equals(price.Cells[2].Value,"149") &&
                price.Cells[5].Value!.ToString()!.Contains("podmíněně",StringComparison.Ordinal),"historic prices and explicit price basis");
            var stock=Select(values,0,"Skladové množství");
            Check(Equals(stock.Cells[1].Value,"0") && Equals(stock.Cells[2].Value,"12"),"zero is genuine observed stock");
            await CapturePolish(app,"05-zmeny-hodnot");
            SelectCell(values,stock.Cells[2]);
            await CopyHistoryCell(cell=>cell==("Number","12"),"stock stays a typed number");
            SelectCell(values,price.Cells[2]);
            await CopyHistoryCell(cell=>cell.Value.StartsWith("⟨podmíněno⟩",StringComparison.Ordinal),"conditional price copied with its flag");

            await ChooseHistoryPair("HistoryValueScope",prepared.InterpretBefore,prepared.InterpretAfter);
            Click(_screen,"HistoryValueRun");
            await Until(()=>HasRow(valueRows,1,"000701") && Available(_screen,"HistoryValueOpenMembers"),"same acquisition reinterpreted");
            Select(valueRows,1,"000701");
            Click(_screen,"HistoryValueOpenMembers");
            await Until(()=>Available(_screen,"HistoryValueDetail") &&
                values.Rows.Cast<DataGridViewRow>().Any(r=>Equals(r.Cells[6].Value,"Změna interpretace")),"mapping cause, no supplier change");
            Select(values,6,"Změna interpretace");
            await DriveModal(_screen,"HistoryValueDetail","HistoryValueEvidenceWindow",async dialog=>
            {
                Check(Find<TextBox>(dialog,"HistoryValueBeforeProof").Text.Contains(prepared.InterpretBefore.ToString(),StringComparison.Ordinal) &&
                    Find<TextBox>(dialog,"HistoryValueAfterProof").Text.Contains(prepared.InterpretAfter.ToString(),StringComparison.Ordinal),
                    "side-by-side proof keeps both generation identities");
                await CapturePolish(dialog,"06-stejna-akvizice");
                Click(dialog,"HistoryValueClose");
            });
            Passed.Add("G3.3 price and stock, raw and interpreted provenance and fixed-unit mapping correction");

            SelectTab(_screen,"HistoryValueModes","Časová historie produktu");
            await DriveModal(_screen,"HistoryTimelineScope","HistoryTimelineWindow",form=>
            {
                var feeds=Find<CheckedListBox>(form,"HistoryTimelineFeeds");
                for(int i=0;i<feeds.Items.Count;i++) feeds.SetItemChecked(i,feeds.Items[i]!.ToString()!.Contains("Ateliér Orion",StringComparison.Ordinal));
                Find<TextBox>(form,"HistoryTimelineProduct1").Text="000701";
                ConfigureValueOptions(form,"HistoryTimelineSettings","HistoryTimeline");
                Click(form,"HistoryTimelineAccept");
                return Task.CompletedTask;
            });
            Click(_screen,"HistoryTimelineRun");
            var history=Grid(_screen,"HistoryTimelineValues");
            await Until(()=>HasRow(history,5,"Bez dostupného indexu") && Find<Button>(_screen,"HistoryTimelineRun").Enabled &&
                Find<ComboBox>(_screen,"HistoryTimelineChartField").Items.Count>0,"chronological values and no-index gap");
            Choose(Find<ComboBox>(_screen,"HistoryTimelineChartField"),"Nákupní cena");
            await CapturePolish(app,"07-cenova-rada");
            SelectTab(_screen,"HistoryTimelineTabs","Akvizice a mezery");
            var evidence=Grid(_screen,"HistoryTimelineEvidence");
            Check(HasRow(evidence,2,"Bez dostupného indexu") &&
                evidence.Rows.Cast<DataGridViewRow>().Any(r=>Equals(r.Cells[6].Value,"1")),"alternate interpretation is one acquisition point");
            app.SetTheme(HubTheme.Dark);
            SelectTab(_screen,"HistoryTimelineTabs","Časová řada");
            Choose(Find<ComboBox>(_screen,"HistoryTimelineChartField"),"Skladové množství");
            await CapturePolish(app,"08-skladova-rada-tmavy-motiv");
            Select(history,2,"Skladové množství");
            await CaptureMenu(app,history,"08b-nabidka-tmavy-motiv");
            await DriveModal(_screen,"HistoryTimelineDetail","HistoryTimelineProofWindow",form=>
            {
                Check(Find<TextBox>(form,"HistoryTimelineProof").Text.Contains("Mapovací revize",StringComparison.Ordinal),"timeline supports record provenance");
                Click(form,"HistoryTimelineProofClose");
                return Task.CompletedTask;
            });
            Click(_screen,"HistoryTimelineRun");
            Click(_screen,"HistoryTimelineCancel");
            await Until(()=>Find<Label>(_screen,"HistoryTimelineStatus").Text.Contains("zrušena",StringComparison.Ordinal) &&
                Find<Button>(_screen,"HistoryTimelineRun").Enabled,"real cancellation from the timeline");

            // Přímé hledání EAN v časové historii: bez dialogu, feedy s EAN se najdou samy.
            Check(Find<TextBox>(_screen,"HistoryTimelineEan").Text=="000701","configured product shown in the EAN field");
            Find<TextBox>(_screen,"HistoryTimelineEan").Text="000705";
            Click(_screen,"HistoryTimelineRun");
            await Until(()=>Find<Label>(_screen,"HistoryTimelineScopeSummary").Text.StartsWith("EAN 000705",StringComparison.Ordinal) &&
                Find<Button>(_screen,"HistoryTimelineRun").Enabled && HasRow(history,3,"235"),"direct EAN loads history without a dialog");
            Check(Application.OpenForms.OfType<Form>().All(f=>f.Name!="HistoryTimelineWindow"),"no scope dialog for a plain EAN");
            await CapturePolish(app,"09-primy-ean");
            Passed.Add("Workflow refinement: plain EAN in the timeline locates its feeds and loads without the scope dialog");

            Click(_screen,"NavigateSearch");
            await Until(()=>Find<Button>(_screen,"SearchRun").Enabled,"ordinary product search");
            Find<TextBox>(_screen,"SearchText").Text="000701";
            Click(_screen,"SearchRun");
            var search=Grid(_screen,"SearchResults");
            await Until(()=>search.RowCount>0 && Find<Button>(_screen,"SearchWindow").Enabled,"product found");
            await DriveModal(_screen,"SearchWindow","SearchRecordWindow",async detail=>
            {
                SelectTab(detail,"SearchRecordTabs","Historie");
                var card=Grid(detail,"SearchHistoryValues");
                await Until(()=>Find<Label>(detail,"SearchHistorySummary").Text.StartsWith("EAN 000701",StringComparison.Ordinal) &&
                    HasRow(card,3,"149") && HasRow(card,3,"120") && HasRow(card,4,"Bez dostupného indexu") &&
                    Find<Button>(detail,"SearchOpenHistory").Enabled,"product card loads its history on its own");
                Check(Find<ComboBox>(detail,"SearchHistoryChartField").Items.Count>0,"card chart offers numeric fields");
                Check(Equals(card.Rows[0].Cells[3].Value,"142") || card.Rows.Cast<DataGridViewRow>().Take(3).Any(r=>Equals(r.Cells[3].Value,"142")),
                    "newest observation first");
                await CapturePolish(detail,"10-karta-historie");
                await DriveModal(detail,"SearchOpenHistory","HistoryTimelineWindow",dialog=>
                {
                    Check(Find<TextBox>(dialog,"HistoryTimelineProduct1").Text=="000701","handoff preserves exact leading zeros");
                    var feeds=Find<CheckedListBox>(dialog,"HistoryTimelineFeeds");
                    Check(feeds.CheckedItems.Count==1 && feeds.CheckedItems[0]!.ToString()!.Contains("Ateliér Orion",StringComparison.Ordinal),
                        "handoff preserves the card's feed scope");
                    Check(Find<DateTimePicker>(dialog,"HistoryTimelineFrom").Checked,"handoff preserves the card's period");
                    Click(dialog,"HistoryTimelineClose");
                    return Task.CompletedTask;
                });
            });
            // Předání do Analýzy přepnulo sekci; karta v hlavním panelu se ověřuje po novém hledání.
            Check(Find<Button>(_screen,"NavigateAnalysis") is {} && Find<Label>(_screen,"HistoryTimelineScopeSummary").Visible,"handoff navigated to Analysis");
            app.SetTheme(HubTheme.Light);
            Click(_screen,"NavigateSearch");
            await Until(()=>Find<Button>(_screen,"SearchRun").Enabled,"search ready again");
            Click(_screen,"SearchRun");
            await Until(()=>search.RowCount>0,"product found again");
            SelectTab(_screen,"SearchRecordTabs","Historie");
            var compact=Grid(_screen,"SearchHistoryValues");
            try
            {
                await Until(()=>HasRow(compact,3,"149") && compact.Rows.Cast<DataGridViewRow>().Any(r=>Equals(r.Cells[3].Value,"149") &&
                    r.Cells[4].Value?.ToString()?.StartsWith("Pozorováno",StringComparison.Ordinal)==true),"card prices use the Analysis price basis");
            }
            catch(TimeoutException)
            {
                await Capture(app,"11-selhani");
                throw new TimeoutException("card prices use the Analysis price basis · "+Find<Label>(_screen,"SearchHistoryStatus").Text+" · "+
                    string.Join(" | ",compact.Rows.Cast<DataGridViewRow>().Select(r=>r.Cells[3].Value+"/"+r.Cells[4].Value)));
            }
            Check(Find<ComboBox>(_screen,"SearchHistoryChartField").Text=="Nákupní cena","price is charted first");
            await CapturePolish(app,"11-karta-historie-svetly");
            Passed.Add("Workflow refinement: product card history tab loads automatically, releases its session and hands off to Analysis");

            app.ShowHome();
            await _module.ShutdownAsync(CancellationToken.None);
            await Task.Run(()=>
            {
                using var db=OpenHistoryFixtureDatabase(catalog);
                using var check=db.CreateCommand();
                check.CommandText="SELECT count(*) FROM GenerationPins";
                Check(Equals(check.ExecuteScalar(),0L),"module shutdown unpins all historical and search sessions");
            });
            Passed.Add("G3.3 true acquisition chart with a gap and alternate interpretation; actual cancellation; safely seeded product detail; pin release at shutdown");

            async Task ChooseHistoryPair(string button,Guid before,Guid after,Func<Form,Task>? more=null)
            {
                await Until(()=>Find<Button>(_screen,button).Enabled,"history configuration idle");
                await DriveModal(_screen,button,"HistoryScopeWindow",async form=>
                {
                    Choose(Find<ComboBox>(form,"HistoryFeed"),"Ateliér Orion · svítidla");
                    await Until(()=>Find<ComboBox>(form,"HistoryBefore").Items.Count>=5,"historical generations loaded");
                    PickGeneration("HistoryBefore",before);PickGeneration("HistoryAfter",after);
                    if(more!=null) await more(form);
                    Click(form,"HistoryAccept");

                    void PickGeneration(string name,Guid id)
                    {
                        var list=Find<ComboBox>(form,name);
                        list.SelectedIndex=Enumerable.Range(0,list.Items.Count).Single(i=>list.Items[i]!.ToString()!.Contains(id.ToString()[..8],StringComparison.Ordinal));
                    }
                });
                await Until(()=>Find<Button>(_screen,button[..^"Scope".Length]+"Run").Enabled,"historical selection committed");
            }

            static void SelectCell(DataGridView grid,DataGridViewCell cell)
            {
                grid.ClearSelection();grid.CurrentCell=cell;cell.Selected=true;
            }

            async Task CopyHistoryCell(Func<(string? Type,string Value),bool> expected,string description)
            {
                bool copied=false;
                for(int retry=0;retry<4 && !copied;retry++)
                {
                    Click(_screen,"HistoryValueCopyFields");
                    try
                    {
                        copied=Find<Label>(_screen,"HistoryValueStatus").Text.StartsWith("Zkopírována tabulka",StringComparison.Ordinal) &&
                            Clipboard.GetDataObject()?.GetDataPresent(XmlSpreadsheet,false)==true &&
                            SpreadsheetRows(ReadClipboard().Xml) is [[var cell]] && expected(cell);
                    }
                    catch(System.Runtime.InteropServices.ExternalException) { }
                    catch(System.Xml.XmlException) { } // Schránku mezitím přepsal jiný proces; zkusí se znovu.
                    if(!copied) await Task.Delay(150);
                }
                if(copied) {Passed.Add("G3.3 Windows clipboard: "+description);return;}

                string status=Find<Label>(_screen,"HistoryValueStatus").Text;
                Check(status=="Schránka je právě nedostupná.","copy failure must report an unavailable Windows clipboard");
                var assembly=values.GetType().Assembly;
                var section=values.Parent;
                while(section!=null && section.GetType().Name!="HistorySection") section=section.Parent;
                Check(section!=null,"historical values belong to the published history section");
                var cellType=assembly.GetType("RadimHub.Modules.XmlFeedExplorer.SearchClipboardCell")!;
                var clipboard=assembly.GetType("RadimHub.Modules.XmlFeedExplorer.SearchClipboard")!;
                var cellMethod=section!.GetType().GetMethod("ChangeCell",BindingFlags.Instance|BindingFlags.NonPublic)!;
                var accessor=cellMethod.CreateDelegate(typeof(Func<,,>).MakeGenericType(typeof(int),typeof(int),cellType),section);
                var selection=values.SelectedCells.Cast<DataGridViewCell>().Select(c=>(c.RowIndex,c.ColumnIndex)).ToArray();
                const BindingFlags methods=BindingFlags.Static|BindingFlags.NonPublic;
                var rectangle=clipboard.GetMethod("Rectangle",methods)!.Invoke(null,[values,selection,accessor]);
                var encoded=clipboard.GetMethod("Encode",methods)!.Invoke(null,[rectangle]);
                var payload=(byte[])encoded!.GetType().GetProperty("Xml")!.GetValue(encoded)!;
                Check(SpreadsheetRows(Encoding.UTF8.GetString(payload).TrimEnd('\0')) is [[var serialized]] && expected(serialized),
                    description+" in serialized UI payload");
                Passed.Add("G3.3 clipboard payload (Windows clipboard was unavailable): "+description);
            }
        }

        private static void ConfigureValueOptions(Form dialog,string tabs,string prefix)
        {
            SelectTab(dialog,tabs,"Sledovaná pole");
            var fields=Find<CheckedListBox>(dialog,prefix+"FieldChoices");
            for(int i=0;i<fields.Items.Count;i++)
            {
                string name=fields.Items[i]!.ToString()!;
                fields.SetItemChecked(i,name=="Nákupní cena" || name=="Název" || name=="Skladové množství" || name.StartsWith("Výška netto",StringComparison.Ordinal));
            }
            SelectTab(dialog,tabs,"Cenový základ");
            Find<TextBox>(dialog,prefix+"AssumeTax").Text="netto";
            Find<TextBox>(dialog,prefix+"AssumeQuantity").Text="1 ks";
        }

        private Task<HistoryFixture> SetupHistory(FeedCatalog catalog)=>Task.Run(async ()=>
        {
            catalog.SetProductSchema(true);
            var fields=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var acquisition=new FeedAcquirer(catalog,worker);
            var mapping=new FeedMapping(catalog,worker);
            var index=new FeedIndex(catalog,worker);
            var dates=new Dictionary<Guid,int>();
            var initial=catalog.ReadHistoryInventory(_feed,limit:1).Acquisitions.SingleOrDefault();
            if(initial!=null) dates[initial.Id]=-30;
            Guid[] keys=[fields["gtin"].Id];
            const string path="/Element:0:4:shop/Element:0:3:row";
            Guid? previous=null;
            IndexDefinition? definition=null;
            var old=await Add(-26,120,5,"000702",duplicate:true);
            var before=await Add(-21,120,0,"000702");
            var gap=await AcquireMain(-17,HistoryXml(135,7,"000702",false));
            var after=await Add(-12,149,12,"000703");
            var original=await Add(-6,142,9,"000703",heightUnit:"cm");
            var corrected=await Build(original.AcquisitionId!.Value,"mm");
            File.WriteAllText(Path.Combine(_root,"fixture-info.json"),JsonSerializer.Serialize(new {Old=old.GenerationId,Before=before.GenerationId,
                Gap=gap,After=after.GenerationId,Original=original.GenerationId,Corrected=corrected.GenerationId}));

            var sourcePath=Path.Combine(_root,"structural-proof.xml");
            var feed=catalog.Load(_otherFeed).Definition;
            catalog.SaveFeed(feed with {Sources=[new(Guid.NewGuid(),SourceKind.File,sourcePath)]});
            await File.WriteAllTextAsync(sourcePath,"<shop xmlns:p='urn:history:old'><row><p:price>100</p:price></row></shop>");
            var oldReceipt=(await acquisition.AcquireAsync(_otherFeed)).AcquisitionId!.Value;
            var oldProfile=await mapping.ProfileSnapshotAsync(_otherFeed,oldReceipt);
            var ns=new Dictionary<string,string>{{"before","urn:history:old"},{"after","urn:history:new"}};
            var oldPrice=new MappingField(Guid.NewGuid(),"Původní cena","before:price",Required:true,Policy:Multiplicity.First);
            var newPrice=new MappingField(Guid.NewGuid(),"Nová cena","after:price",Required:true,Policy:Multiplicity.First);
            var oldMapping=catalog.CreateDraft(_otherFeed,new(path,ns,[oldPrice]));
            oldMapping=catalog.Confirm(oldMapping.RevisionId,oldProfile.Id,path);
            catalog.SaveUpdatePolicy(_otherFeed,new(new(IndexMode.Semantic,RevisionId:oldMapping.RevisionId)));
            catalog.CreateDraft(_otherFeed,new(path,ns,[oldPrice,newPrice]));
            await File.WriteAllTextAsync(sourcePath,"<shop xmlns:p='urn:history:new'><row><p:price>125</p:price></row></shop>");
            var newReceipt=(await acquisition.AcquireAsync(_otherFeed)).AcquisitionId!.Value;
            await mapping.ProfileSnapshotAsync(_otherFeed,newReceipt);
            var nsEvent=catalog.ReadStructureEvents(new(new([_otherFeed]))).Rows.Single(item=>item.Kind==StructureChangeKind.Namespace);

            using(var db=OpenHistoryFixtureDatabase(catalog))
            using(var tx=db.BeginTransaction())
            {
                using var cmd=db.CreateCommand();cmd.Transaction=tx;
                cmd.CommandText="UPDATE FeedAcquisitions SET acquired=$time WHERE id=$id";
                var time=cmd.Parameters.Add("$time",SqliteType.Text);
                var id=cmd.Parameters.Add("$id",SqliteType.Text);
                var calendar=DateTimeOffset.Now.Date.AddHours(9);
                foreach(var receipt in dates)
                {
                    time.Value=new DateTimeOffset(calendar.AddDays(receipt.Value)).ToString("O");
                    id.Value=receipt.Key.ToString();cmd.ExecuteNonQuery();
                }
                cmd.Parameters.Clear();
                cmd.CommandText="""
                    INSERT INTO StructureMonitorEvents
                    SELECT $id,feed,NULL,NULL,0,previous,current,algorithm,0,NULL,kind,importance,impact,beforePath,afterPath,uncertain,cardinality
                    FROM StructureMonitorEvents WHERE id=$original
                    """;
                cmd.Parameters.AddWithValue("$id",Guid.NewGuid().ToString());
                cmd.Parameters.AddWithValue("$original",nsEvent.Id.ToString());
                Check(cmd.ExecuteNonQuery()==1,"fixture includes one undated legacy edge");
                tx.Commit();
            }
            return new HistoryFixture(old.GenerationId,before.GenerationId,after.GenerationId,original.GenerationId,corrected.GenerationId);

            async Task<GenerationIdentity> Add(int day,int price,int stock,string alternative,bool duplicate=false,string? heightUnit=null)
            {
                Guid receipt=await AcquireMain(day,HistoryXml(price,stock,alternative,duplicate));
                return await Build(receipt,heightUnit);
            }

            async Task<Guid> AcquireMain(int day,string xml)
            {
                await File.WriteAllTextAsync(_fixture,xml);
                var receipt=(await acquisition.AcquireAsync(_feed)).AcquisitionId!.Value;
                dates[receipt]=day;return receipt;
            }

            async Task<GenerationIdentity> Build(Guid receipt,string? heightUnit)
            {
                if(definition==null || heightUnit!=null)
                {
                    var profile=await mapping.ProfileSnapshotAsync(_feed,receipt);
                    var plan=new MappingPlan(path,new(),[Bind("gtin","id"),Bind("name","name"),Bind("purchase_price","price"),
                        Bind("currency","currency"),Bind("stock","stock"),Bind("net_height","height",
                            new(new(PhysicalQuantity.Length,"m"),[],Fixed:new(heightUnit??"mm",true)))]);
                    var draft=catalog.SaveEditorDraft(_feed,definition?.RevisionId,plan,keys);
                    var preview=await mapping.PreviewEditorAsync(_feed,receipt,profile.Id,plan,keys,[1]);
                    var verified=catalog.ConfirmEditorDraft(draft.RevisionId,receipt,profile.Id,preview.Proof);
                    definition=new(IndexMode.Semantic,path,RevisionId:verified.RevisionId,KeyFields:keys);
                }
                var result=await index.BuildAsync(_feed,definition);
                catalog.ActivateGeneration(result.Identity,previous);
                previous=result.Identity.GenerationId;
                return result.Identity;
            }

            MappingField Bind(string key,string selector,UnitNormalization? units=null)
            {
                var field=fields[key];
                return new(field.Id,field.Name,selector,field.Category,Policy:Multiplicity.First,Type:field.Type,Normalization:units);
            }
        });

        private SqliteConnection OpenHistoryFixtureDatabase(FeedCatalog catalog)
        {
            string moduleRoot=Field<string>(catalog,"Root");
            Check(Path.GetFullPath(moduleRoot).StartsWith(Path.GetFullPath(_root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
                "fixture SQL only targets the isolated workspace");
            var db=new SqliteConnection(new SqliteConnectionStringBuilder
                {DataSource=Path.Combine(moduleRoot,"library","feed.db"),Pooling=false,ForeignKeys=true}.ToString());
            db.Open();return db;
        }

        private static string HistoryXml(int price,int stock,string alternative,bool duplicate)
        {
            string Row(string id,string name,int value,int quantity,int height)=>
                $"<row><id>{id}</id><name>{name}</name><price>{value}</price><currency>CZK</currency><stock>{quantity}</stock><height>{height}</height></row>";
            return "<shop>"+Row("000701","Stolní lampa Mira",price,stock,850)+Row("000705","Stojací lampa Vega",235,7,1100)+
                Row(alternative,alternative=="000702"?"Lampička Delta":"Svítidlo Polaris",189,6,650)+
                (duplicate?Row("000707","Dvojí nabídka I",95,3,400)+Row("000707","Dvojí nabídka II",99,2,410):"")+"</shop>";
        }
    }
}
