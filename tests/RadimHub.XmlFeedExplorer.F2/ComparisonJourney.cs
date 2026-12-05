using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginComparisonJourney(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle-=BeginComparisonJourney;
        Control.CheckForIllegalCrossThreadCalls=true;
        string output=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_G1_EVIDENCE")!);
        try
        {
            var journey=new MappingJourney(app,output);
            await journey.VerifyComparison(app);
            File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Tests=journey.Passed,Images=journey.DpiImages
            },new JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception error)
        {
            File.WriteAllText(Path.Combine(output,"failed.txt"),error.ToString());
            Environment.ExitCode=1;
        }
        finally {if(!app.IsDisposed) app.Close();}
    }

    private sealed partial class MappingJourney
    {
        internal async Task VerifyComparison(MainForm app)
        {
            await OpenShell();
            app.ClientSize=new(1560,940);
            var catalog=_scheduler.Catalog;
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var acquirer=new FeedAcquirer(catalog,worker);
            var mapper=new FeedMapping(catalog,worker);
            var index=new FeedIndex(catalog,worker);
            var third=Guid.NewGuid();
            var missing=Guid.NewGuid();
            var basis=await Task.Run(async ()=>
            {
                catalog.SetProductSchema(true);
                catalog.SaveFeed(new(third,"Studio Vega · osvětlení",[new(Guid.NewGuid(),SourceKind.File,Path.Combine(_root,$"{third:N}.xml"))],[]));
                catalog.SaveFeed(new(missing,"Sklad Delta · bez indexu",[new(Guid.NewGuid(),SourceKind.File,Path.Combine(_root,"not-indexed.xml"))],[]));
                var first=await Seed(_feed,"feed","r",
                    Entry("000701","Orion","L-1","Stolní lampa Luna","2","320","skladem","850 mm")+
                    Entry("000702","Orion","L-2","Svítidlo Nova","0","510","vyprodáno","600 mm"));
                await Seed(_otherFeed,"katalog","p",
                    Entry("000701","Orion","L-1","Stolní lampa Luna","10","375","na objednávku","85 cm")+
                    Entry("000703","Atlas","M-3","Stropní svítidlo Mira","4","640","skladem","56 cm"));
                await Seed(third,"items","item",
                    Entry("000701","Orion","L-1","Stolní lampa Luna","2","390","do 3 dnů","0.85")+
                    Entry("000705","Vega","V-5","Lampa Spica","3","245","skladem","0.55")+
                    Entry("000705","Vega","V-5","Lampa Spica · jiný záznam","5","250","skladem","0.55"),true);
                return first;
            });

            Click(_screen,"NavigateAnalysis");
            await DriveModal(_screen,"AnalysisConfigure","AnalysisSettings",async dialog=>
            {
                Find<CheckBox>(dialog,"AnalysisAllFeeds").Checked=false;
                Mark(dialog,"AnalysisGroupChoices","Ukázkové zdroje");
                Mark(dialog,"AnalysisFeedChoices","Studio Vega");
                Mark(dialog,"AnalysisFeedChoices","Sklad Delta");
                Choose(Find<ComboBox>(dialog,"AnalysisReference"),"Ateliér Orion");
                foreach(string field in new[]{"Dostupnost","Nákupní cena","Skladové množství","Výška netto"})
                    Mark(dialog,"AnalysisFieldChoices",field);
                SelectTab(dialog,"AnalysisSettingsTabs","Ceny");
                Find<TextBox>(dialog,"AnalysisAssumeTax").Text="netto";
                Find<TextBox>(dialog,"AnalysisAssumeQuantity").Text="1 ks";
                SelectTab(dialog,"AnalysisSettingsTabs","Rozsah a pole");
                await CapturePolish(dialog,"01-nastaveni-porovnani");
                Click(dialog,"AnalysisUseSettings");
            });
            var results=Grid(_screen,"AnalysisResults");
            var start=Find<Button>(_screen,"AnalysisRun");
            Click(_screen,"AnalysisRun");
            await Until(()=>results.RowCount==4 && start.Enabled,"EAN comparison published");
            var common=Select(results,0,"000701");
            Check(common.Cells[2].Value?.ToString()=="3" && common.Cells[4].Value?.ToString()?.Contains("320–390 CZK")==true &&
                HasRow(results,0,"000702") && HasRow(results,0,"000703"),"shared and exclusive EANs and compatible price range");
            Click(_screen,"AnalysisOpen");
            await Until(()=>Grid(_screen,"AnalysisPresence").RowCount==4 && start.Enabled,"presence and unknown supplier shown");
            await CapturePolish(app,"02-souhrn-a-vysledky");
            Clipboard.Clear();
            results.ClearSelection();
            results.CurrentCell=common.Cells[0];
            common.Cells[0].Selected=true;
            Click(_screen,"AnalysisCopy");
            await Until(()=>Clipboard.GetDataObject()?.GetDataPresent(XmlSpreadsheet,false)==true,"typed identity clipboard");
            Check(SpreadsheetRows(ReadClipboard().Xml).Single().Single()==("String","000701"),"clipboard preserves leading zeros");

            var filter=Find<ComboBox>(_screen,"AnalysisFilter");
            Choose(filter,"Nejednoznačné identity");
            Click(_screen,"AnalysisApply");
            await Until(()=>results.RowCount==1 && HasRow(results,0,"000705") && start.Enabled,"global ambiguity filter");
            Click(_screen,"AnalysisOpen");
            var records=Grid(_screen,"AnalysisRecords");
            await Until(()=>records.RowCount==2 && start.Enabled,"all duplicate records visible");
            SelectTab(_screen,"AnalysisDetailTabs","Záznamy");
            await CapturePolish(app,"03-nejednoznacna-identita");

            Choose(filter,"Všechny identity");
            Click(_screen,"AnalysisApply");
            await Until(()=>results.RowCount==4 && start.Enabled,"full result restored");
            Select(results,0,"000701");
            Click(_screen,"AnalysisOpen");
            await Until(()=>records.RowCount==3 && start.Enabled,"three exact members of the shared key");
            SelectTab(_screen,"AnalysisDetailTabs","Hodnoty");
            var values=Grid(_screen,"AnalysisValues");
            Check(values.Rows.Cast<DataGridViewRow>().Any(r=>Equals(r.Cells[2].Value,"0.85") &&
                r.Cells[6].Value?.ToString()?.Contains("Deklarovaná")==true) &&
                values.Rows.Cast<DataGridViewRow>().Any(r=>r.Cells[6].Value?.ToString()?.Contains("historická") ==true),
                "matching normalized dimensions and historical source visibly distinct");
            Check(values.Rows.Cast<DataGridViewRow>().Any(r=>Equals(r.Cells[2].Value,"na objednávku") &&
                r.Cells[6].Value?.ToString()?.StartsWith("Rozdíl")==true),"different interpreted availability");
            var split=Find<SplitContainer>(_screen,"AnalysisComparison");
            split.SplitterDistance=split.Panel1MinSize+30;
            int priceRow=values.Rows.Cast<DataGridViewRow>().First(r=>Equals(r.Cells[2].Value,"375")).Index;
            values.CurrentCell=values.Rows[priceRow].Cells[2];
            await CapturePolish(app,"04-porovnani-hodnot");
            Clipboard.Clear();
            Click(_screen,"AnalysisCopyValues");
            await Until(()=>Clipboard.GetDataObject()?.GetDataPresent(XmlSpreadsheet,false)==true,"typed price clipboard");
            Check(SpreadsheetRows(ReadClipboard().Xml).Single().Single()==("Number","375"),"clipboard price retains numeric type");

            await Task.Run(async ()=>
            {
                await File.WriteAllTextAsync(_fixture,"<feed>"+Entry("000799","Orion","L-2","Nová položka","1","999","skladem","600 mm")+"</feed>");
                await acquirer.AcquireAsync(_feed);
                var ready=await index.BuildAsync(_feed,basis.Definition);
                catalog.ActivateGeneration(ready.Identity,basis.Identity.GenerationId);
            });
            SelectTab(_screen,"AnalysisDetailTabs","Záznamy");
            Select(records,0,"Ateliér Orion · svítidla");
            await DriveModal(_screen,"AnalysisOpenRecord","AnalysisRecordWindow",async dialog=>
            {
                var detail=Grid(dialog,"SearchDetailValues");
                await Until(()=>HasRow(detail,3,"000701"),"borrowed detail opens original pinned record after activation");
                Click(dialog,"SearchCloseWindow");
            });
            Passed.Add("Combined group and feed scope, EAN, prices, availability, historical units, ambiguity, typed copy and pinned result detail");

            app.SetTheme(HubTheme.Dark);
            SelectTab(_screen,"AnalysisWorkspace","Pokrytí");
            var coverage=Grid(_screen,"AnalysisCoverage");
            Check(HasRow(coverage,1,"Bez indexu"),"unindexed supplier distinguished");
            await CapturePolish(app,"05-pokryti-tmavy-motiv");
            await Until(()=>start.Enabled,"record window closed");
            await DriveModal(_screen,"AnalysisConfigure","AnalysisSettings",dialog=>
            {
                Choose(Find<ComboBox>(dialog,"AnalysisIdentity1"),"Značka");
                Choose(Find<ComboBox>(dialog,"AnalysisIdentity2"),"Kód výrobce");
                Click(dialog,"AnalysisUseSettings");
                return Task.CompletedTask;
            });
            SelectTab(_screen,"AnalysisWorkspace","Výsledky");
            await Until(()=>start.Enabled,"new comparison enabled");
            Click(_screen,"AnalysisRun");
            Click(_screen,"AnalysisCancel");
            await Until(()=>start.Enabled,"canceled run drained");
            Click(_screen,"AnalysisRun");
            await Until(()=>results.RowCount==4 && start.Enabled && results.Rows.Cast<DataGridViewRow>().Any(r=>
                r.Cells[0].Value?.ToString()?.Contains("„Orion“ + „L-1“")==true),"new composite-key run completed");
            await CapturePolish(app,"06-slozena-identita");
            Click(_screen,"AnalysisRun");
            await _module.ShutdownAsync(CancellationToken.None);
            // Since SPB-07D.5.2 the shutdown retires the module's catalog instance (CatalogRetired); the stored pins are read
            // through a fresh instance over the same catalog.
            var stored=new FeedCatalog(new RadimHub.Core.HubPaths(_root).ModuleDirectory("XmlFeedExplorer"));
            Check(stored.ReadStorage(_feed).Pinned==0 && stored.ReadStorage(_otherFeed).Pinned==0 &&
                stored.ReadStorage(third).Pinned==0,"shutdown drains comparison and releases pins");
            Passed.Add("Dark coverage, explicit cancellation, fresh composite key and module shutdown during a new operation");

            async Task<(GenerationIdentity Identity,IndexDefinition Definition)> Seed(Guid feed,string root,string item,string entries,bool legacy=false)
            {
                string file=feed==_feed?_fixture:Path.Combine(_root,$"{feed:N}.xml");
                await File.WriteAllTextAsync(file,$"<{root}>{entries.Replace("<r>",$"<{item}>",StringComparison.Ordinal).Replace("</r>",$"</{item}>",StringComparison.Ordinal)}</{root}>");
                catalog.SaveFeed(catalog.Load(feed).Definition with {Sources=[new(Guid.NewGuid(),SourceKind.File,file)]});
                var snapshot=(await acquirer.AcquireAsync(feed)).AcquisitionId!.Value;
                var profile=await mapper.ProfileSnapshotAsync(feed,snapshot);
                var fields=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
                var plan=new MappingPlan($"/Element:0:{root.Length}:{root}/Element:0:{item.Length}:{item}",new(),
                    [Bind("gtin","e"),Bind("brand","b"),Bind("mpn","pn"),Bind("name","n"),Bind("stock","q"),
                     Bind("purchase_price","p"),Bind("currency","c"),Bind("availability","a"),
                     Bind("net_height","h",legacy?null:new(new(PhysicalQuantity.Length,"m"),[new(UnitSourceKind.Inline)]))]);
                var draft=catalog.SaveEditorDraft(feed,null,plan,[]);
                var preview=await mapper.PreviewEditorAsync(feed,snapshot,profile.Id,plan,[],[1]);
                var revision=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,profile.Id,preview.Proof);
                var definition=new IndexDefinition(IndexMode.Semantic,RevisionId:revision.RevisionId);
                var ready=await index.BuildAsync(feed,definition);
                catalog.ActivateGeneration(ready.Identity,null);
                return (ready.Identity,definition);

                MappingField Bind(string key,string selector,UnitNormalization? units=null)
                {
                    var field=fields[key];
                    return new(field.Id,field.Name,selector,field.Category,Required:field.Required,Policy:Multiplicity.First,
                        Type:field.Type,Normalization:units);
                }
            }
        }

        private static void Mark(Form dialog,string name,string startsWith)
        {
            var list=Find<CheckedListBox>(dialog,name);
            int at=Enumerable.Range(0,list.Items.Count).Single(i=>list.Items[i]?.ToString()?.StartsWith(startsWith,StringComparison.Ordinal)==true);
            list.SetItemChecked(at,true);
        }

        private static string Entry(string e,string brand,string pn,string name,string stock,string price,string availability,string height)=>
            $"<r><e>{e}</e><b>{brand}</b><pn>{pn}</pn><n>{name}</n><q>{stock}</q><p>{price}</p><c>CZK</c><a>{availability}</a><h>{height}</h></r>";
    }
}
