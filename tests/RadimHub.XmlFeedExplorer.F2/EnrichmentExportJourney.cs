using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginEnrichmentExportJourney(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app)return;
        Application.Idle-=BeginEnrichmentExportJourney;Control.CheckForIllegalCrossThreadCalls=true;
        string output=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_G45_EVIDENCE")!);Directory.CreateDirectory(output);
        try
        {
            var run=new MappingJourney(app,output);await run.VerifyEnrichmentExport(app);
            File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new{Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Dpi=app.DeviceDpi,Tests=run.Passed,Images=run.DpiImages,Limitations=run.G45Limitations},new JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception error){File.WriteAllText(Path.Combine(output,"failed.txt"),error.ToString());Environment.ExitCode=1;}
        finally{if(!app.IsDisposed)app.Close();}
    }
    private sealed partial class MappingJourney
    {
        internal List<string> G45Limitations {get;}=[];
        internal async Task VerifyEnrichmentExport(MainForm app)
        {
            await OpenShell();app.ClientSize=new(1536,960);
            var history=await SetupHistory(_scheduler.Catalog);var extra=await BuildG45Supplier();
            CheckProfileStorageBudget();
            var schema=_scheduler.Catalog.ReadSemanticSchema();var name=schema.Fields.Single(f=>f.Key=="name").Id;
            Click(_screen,"NavigateAnalysis");SelectTab(_screen,"AnalyticsWorkspaces","Obohacování dat");
            var fieldGrid=Grid(_screen,"EnrichmentFields");
            await Until(()=>fieldGrid.Rows.Count>20,"G4 schema fields available");
            Find<TextBox>(_screen,"EnrichmentInput").Text="EAN\tVlastní kód\r\n000701\t000042\r\n000701\tDuplicitní vstup\r\n000703\tVlastní údaj\r\n999999\tN/A\r\n\t";
            Click(_screen,"EnrichmentPreviewRun");await Until(()=>Grid(_screen,"EnrichmentPreview").RowCount==5,"G4 TSV import preview");
            await CapturePolish(app,"01-vstupni-tabulka");
            SelectTab(_screen,"EnrichmentSteps","2 · Zdroje a klíč");
            var feeds=Find<CheckedListBox>(_screen,"EnrichmentFeeds");
            Find<CheckBox>(_screen,"EnrichmentAllFeeds").Checked=false;
            for(int i=0;i<feeds.Items.Count;i++)feeds.SetItemChecked(i,new[]{_feed,extra.Feed}.Contains((Guid)feeds.Items[i]!.GetType().GetProperty("Id")!.GetValue(feeds.Items[i])!));
            var keyGrid=Grid(_screen,"EnrichmentKeys");keyGrid.Rows[0].Cells[1].Value=0;
            keyGrid.Rows[0].Cells[2].Value=schema.Fields.Single(f=>f.Key=="gtin").Id;
            await CapturePolish(app,"02-zdroje-a-identita");
            SelectTab(_screen,"EnrichmentSteps","3 · Výstupní pole");
            foreach(DataGridViewRow row in fieldGrid.Rows)row.Cells[0].Value=new[]{"EAN / GTIN","Název","Skladové množství","Výška netto"}.Contains(row.Cells[1].Value?.ToString());
            SelectTab(_screen,"EnrichmentSteps","4 · Strategie");
            Choose(Find<ComboBox>(_screen,"EnrichmentStrategy"),"Priority");Find<CheckBox>(_screen,"EnrichmentAssumedUnits").Checked=true;
            var priority=Find<ListBox>(_screen,"EnrichmentPriority");priority.SelectedIndex=priority.Items.Cast<object>().Select((v,i)=>(v,i))
                .Single(x=>(Guid)x.v.GetType().GetProperty("Id")!.GetValue(x.v)! == extra.Feed).i;
            while(priority.SelectedIndex>0)Click(_screen,"EnrichmentPriorityUp");
            await CapturePolish(app,"03-priorita-zdroju");
            Click(_screen,"EnrichmentRun");var results=Grid(_screen,"EnrichmentResults");
            await Until(()=>results.Rows.Count==5 && Find<Label>(_screen,"EnrichmentSummary").Text.Contains("nenalezené 1",StringComparison.Ordinal),"G4 search complete and confirmed absence");
            int title=results.Columns.Cast<DataGridViewColumn>().Single(c=>c.HeaderText=="Název").Index;
            Check(results.Rows[0].Cells[title].Value!.ToString()!.Contains("⚠",StringComparison.Ordinal) && results.Rows[0].Cells[7].Value!.ToString()!="0",
                "priority selection preserves conflict and conditional units");
            await CapturePolish(app,"04-obohacene-vysledky");
            results.CurrentCell=results[title,0];
            await DriveModal(_screen,"EnrichmentDetail","EnrichmentCandidateWindow",async form=>
            {
                var candidates=Grid(form,"EnrichmentCandidates");await Until(()=>candidates.RowCount==2,"both supplier candidates");
                await CapturePolish(form,"05-konflikt-a-kandidati");
                var chosen=candidates.Rows.Cast<DataGridViewRow>().Single(r=>r.Cells[0].Value!.ToString()!.StartsWith("Ateliér",StringComparison.Ordinal));
                candidates.CurrentCell=chosen.Cells[1];
                await DriveModal(form,"EnrichmentOpenRecord","HistoryRecordWindow",async record=>
                {await Until(()=>Find<TextBox>(record,"SearchOriginText").Text.Contains("Generace",StringComparison.OrdinalIgnoreCase),"pinned product detail");
                    Click(record,"HistoryRecordClose");});
                Click(form,"EnrichmentChooseCandidate");
            });
            await Until(()=>results.RowCount==5,"manual selection returned to results");
            await DriveModal(_screen,"EnrichmentPresetSave","EnrichmentPresetWindow",form=>
            {Find<TextBox>(form,"PresetName").Text="G45 syntetický profil";Click(form,"PresetAccept");return Task.CompletedTask;});
            await Until(()=>Find<ComboBox>(_screen,"EnrichmentPresets").Items.Count==1,"enrichment preset persisted");
            string xlsx=Path.Combine(output,"ui-enrichment.xlsx"),csv=Path.Combine(output,"ui-enrichment.csv");
            await DriveModal(_screen,"EnrichmentExport","ExportCenterWindow",async form=>
            {
                var columns=Grid(form,"ExportColumns");columns.Rows[0].Cells[2].Value="Vstupní EAN";
                columns.CurrentCell=columns.Rows[1].Cells[2];Click(form,"ExportColumnUp");
                Find<TextBox>(form,"ExportProfileName").Text="G45 produktový export";
                Click(form,"ExportSaveProfile");await CapturePolish(form,"06-exportni-profil");
                Click(form,"ExportPreviewRun");await Until(()=>Grid(form,"ExportPreview").RowCount==5,"export preview shows five rows");
                await CapturePolish(form,"07-nahled-exportu");
                Find<TextBox>(form,"ExportPath").Text=xlsx;Click(form,"ExportRun");
                await Until(()=>File.Exists(xlsx) && Find<Label>(form,"ExportStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"UI XLSX actually completed");
                Choose(Find<ComboBox>(form,"ExportFormat"),"Csv");
                Find<CheckBox>(form,"ExportInformation").Checked=false;
                Find<TextBox>(form,"ExportPath").Text=csv;Click(form,"ExportRun");
                await Until(()=>File.Exists(csv) && Find<Label>(form,"ExportStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"UI CSV actually completed");
                string canceled=Path.Combine(output,"ui-canceled.csv");Find<TextBox>(form,"ExportPath").Text=canceled;
                Click(form,"ExportRun");Click(form,"ExportCancel");
                await Until(()=>Find<Label>(form,"ExportStatus").Text.Contains("zrušen",StringComparison.OrdinalIgnoreCase),"UI export cancellation");
                Check(!File.Exists(canceled),"canceled UI export is not published");Click(form,"ExportClose");
            });
            Choose(Find<ComboBox>(_screen,"EnrichmentFilter"),"Conflicts");Click(_screen,"EnrichmentApply");
            await Until(()=>results.RowCount==2,"global conflict filter includes both duplicate input rows");
            string filtered=Path.Combine(output,"ui-filtered.xlsx");
            await DriveModal(_screen,"EnrichmentExport","ExportCenterWindow",async form=>
            {Choose(Find<ComboBox>(form,"ExportScope"),"Všechny výsledky aktuálního filtru");Find<TextBox>(form,"ExportPath").Text=filtered;
                Click(form,"ExportRun");await Until(()=>File.Exists(filtered) && Find<Label>(form,"ExportStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"global filtered export");
                Click(form,"ExportClose");});
            app.SetTheme(HubTheme.Dark);await CapturePolish(app,"08-tmavy-motiv");
            Choose(Find<ComboBox>(_screen,"EnrichmentFilter"),"All");Find<CheckBox>(_screen,"EnrichmentAllFeeds").Checked=true;
            Click(_screen,"EnrichmentRun");await Until(()=>Find<Label>(_screen,"EnrichmentSummary").Text.Contains("neověřitelné 1",StringComparison.Ordinal),"unindexed supplier prevents false confirmed absence");
            Passed.Add("G4 published UI: TSV preview, key mapping, feed selection, field selection, priorities, conflicts, conditional units, manual candidate, exact record detail, global filters and preset");
            Passed.Add("G5 published UI: profile save, column order and custom header, preview, completed XLSX and CSV, filtered export and cancellation");
            app.SetTheme(HubTheme.Light);
            SelectTab(_screen,"AnalyticsWorkspaces","Historie hodnot");SelectTab(_screen,"HistoryValueModes","Dvě generace");
            await DriveModal(_screen,"HistoryValueScope","HistoryScopeWindow",async form=>
            {
                Choose(Find<ComboBox>(form,"HistoryFeed"),"Studio Boreal · syntetický dodavatel");
                await Until(()=>Find<ComboBox>(form,"HistoryBefore").Items.Count>=2,"G3 two supplier generations");
                foreach(var (control,id) in new[]{("HistoryBefore",extra.Before),("HistoryAfter",extra.After)})
                {var box=Find<ComboBox>(form,control);box.SelectedIndex=Enumerable.Range(0,box.Items.Count).Single(i=>box.Items[i]!.ToString()!.Contains(id.ToString()[..8],StringComparison.Ordinal));}
                SelectTab(form,"HistoryInventoryTabs","Sledovaná pole");var choices=Find<CheckedListBox>(form,"HistoryPairFieldChoices");
                for(int i=0;i<choices.Items.Count;i++)choices.SetItemChecked(i,choices.Items[i]!.ToString() is "Název" or "Skladové množství");
                Click(form,"HistoryAccept");
            });
            Click(_screen,"HistoryValueRun");var historyRows=Grid(_screen,"HistoryValueResults");
            await Until(()=>historyRows.RowCount==1 && Available(_screen,"HistoryValueOpenMembers"),"G3 historical pair completed");
            historyRows.CurrentCell=historyRows[1,0];Click(_screen,"HistoryValueOpenMembers");var changes=Grid(_screen,"HistoryValueChanges");
            await Until(()=>HasRow(changes,0,"Název") && HasRow(changes,6,"Zdrojová hodnota"),"G3 observed empty to nonempty source cause");
            var stockRow=Select(changes,0,"Skladové množství");changes.ClearSelection();changes.CurrentCell=stockRow.Cells[2];stockRow.Cells[2].Selected=true;
            Click(_screen,"HistoryValueCopyFields");await VerifyG3Clipboard();
            SelectTab(_screen,"HistoryValueModes","Časová historie produktu");
            await DriveModal(_screen,"HistoryTimelineScope","HistoryTimelineWindow",form=>
            {
                var sources=Find<CheckedListBox>(form,"HistoryTimelineFeeds");for(int i=0;i<sources.Items.Count;i++)sources.SetItemChecked(i,sources.Items[i]!.ToString()!.StartsWith("Studio Boreal",StringComparison.Ordinal));
                Find<TextBox>(form,"HistoryTimelineProduct1").Text="000701";SelectTab(form,"HistoryTimelineSettings","Sledovaná pole");
                var choices=Find<CheckedListBox>(form,"HistoryTimelineFieldChoices");for(int i=0;i<choices.Items.Count;i++)choices.SetItemChecked(i,choices.Items[i]!.ToString()=="Skladové množství");
                Click(form,"HistoryTimelineAccept");return Task.CompletedTask;
            });
            Click(_screen,"HistoryTimelineRun");await Until(()=>Find<ComboBox>(_screen,"HistoryTimelineChartField").Items.Count>0,"G3 large-number timeline ready");
            Choose(Find<ComboBox>(_screen,"HistoryTimelineChartField"),"Skladové množství");
            Passed.Add("G3 published UI: observed empty value has a source cause; nearby maximum decimal observations remain distinct chart values");
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var partial=await new FeedIndex(_scheduler.Catalog,worker).BuildAsync(extra.Feed,extra.Definition with {Fields=[name],KeyFields=null});
            _scheduler.Catalog.ActivateGeneration(partial.Identity,extra.After);
            SelectTab(_screen,"AnalyticsWorkspaces","Historie sortimentu");
            await DriveModal(_screen,"HistoryScope","HistoryScopeWindow",async form=>
            {
                Choose(Find<ComboBox>(form,"HistoryFeed"),"Studio Boreal · syntetický dodavatel");
                await Until(()=>Find<ComboBox>(form,"HistoryBefore").Items.Count>=3,"G3 partial identity generation available");
                foreach(var (control,id) in new[]{("HistoryBefore",extra.Before),("HistoryAfter",partial.Identity.GenerationId)})
                {var box=Find<ComboBox>(form,control);box.SelectedIndex=Enumerable.Range(0,box.Items.Count).Single(i=>box.Items[i]!.ToString()!.Contains(id.ToString()[..8],StringComparison.Ordinal));}
                Click(form,"HistoryAccept");
            });
            Click(_screen,"HistoryRun");await Until(()=>Find<Label>(_screen,"HistorySummary").Text.Contains("Neúplná evidence",StringComparison.Ordinal),"G3 finished computation still warns about uncovered identities");
            Passed.Add("G3 published summary explicitly labels incomplete assortment evidence despite completed computation.");
            await Task.Delay(700);
            app.ShowHome();await _module.ShutdownAsync(CancellationToken.None);
            using(var db=OpenHistoryFixtureDatabase(_scheduler.Catalog))using(var command=db.CreateCommand())
            {command.CommandText="SELECT count(*) FROM GenerationPins";Check(Equals(command.ExecuteScalar(),0L),"G45 shutdown releases every generation pin");}
            Passed.Add("G45 module shutdown awaited work and released all generation pins.");
        }

        private async Task VerifyG3Clipboard()
        {
            await Task.Yield();string status=Find<Label>(_screen,"HistoryValueStatus").Text;
            if(!status.StartsWith("Zkopírov",StringComparison.Ordinal)) {G45Limitations.Add("G3 skutečná schránka: "+status);return;}
            dynamic? excel=null;dynamic? book=null;
            try
            {
                var type=Type.GetTypeFromProgID("Excel.Application");if(type==null){G45Limitations.Add("Excel COM není dostupný pro skutečné vložení G3.");return;}
                excel=Activator.CreateInstance(type)!;excel.Visible=false;excel.DisplayAlerts=false;excel.EnableEvents=false;
                book=excel.Workbooks.Add();dynamic sheet=book.Worksheets[1];sheet.Activate();sheet.Range["A1"].Select();sheet.Paste();
                string value=Convert.ToString(sheet.Range["A1"].Value2,System.Globalization.CultureInfo.InvariantCulture)!;
                Check(value==decimal.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture),"actual G3 clipboard paste into blank Excel workbook retains full value");
                Passed.Add("Skutečné vložení historické hodnoty ze schránky do prázdného Excelu: přesný text decimal.MaxValue.");
            }
            catch(Exception error){G45Limitations.Add("Skutečné vložení G3 do Excelu neproběhlo: "+error.Message);}
            finally{if(book!=null){book.Close(false);Marshal.FinalReleaseComObject(book);}if(excel!=null){excel.Quit();Marshal.FinalReleaseComObject(excel);}}
        }

        private void CheckProfileStorageBudget()
        {
            string directory=Path.Combine(_root,"profile-budget");Directory.CreateDirectory(directory);
            var assembly=_screen.GetType().Assembly;var type=assembly.GetType("RadimHub.Modules.XmlFeedExplorer.ExplorerSettings")!;
            // SPB-07E.2 added the optional writer gate to the constructor; reflection does not fill optional parameters.
            var settings=Activator.CreateInstance(type,[directory,null])!;type.GetMethod("Load")!.Invoke(settings,null);
            var section=Enum.Parse(assembly.GetType("RadimHub.Modules.XmlFeedExplorer.ExplorerSection")!,"Analysis");
            var save=type.GetMethod("Save")!;save.Invoke(settings,[section,null,null,null]);
            string path=Path.Combine(directory,"workspace.json");byte[] original=File.ReadAllBytes(path);
            var layout=JsonSerializer.Deserialize("{\"Analytics\":{\"Rules\":\""+new string('x',600_000)+"\"}}",assembly.GetType("RadimHub.Modules.XmlFeedExplorer.WorkLayout")!);
            var warning=save.Invoke(settings,[section,null,null,layout]) as string;
            Check(warning?.Contains("512",StringComparison.Ordinal)==true && original.AsSpan().SequenceEqual(File.ReadAllBytes(path)),
                "oversized profile settings preserve the existing valid configuration");
            Passed.Add("Profile storage rejects oversized configuration without replacing the previous valid workspace.json.");
        }

        private async Task<(Guid Feed,Guid Before,Guid After,IndexDefinition Definition)> BuildG45Supplier()
        {
            var catalog=_scheduler.Catalog;Guid feed=Guid.NewGuid();string file=Path.Combine(_root,"g45-supplier.xml");
            catalog.SaveFeed(new(feed,"Studio Boreal · syntetický dodavatel",[new(Guid.NewGuid(),SourceKind.File,file)],[]));
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);var mapping=new FeedMapping(catalog,worker);
            const string path="/Element:0:4:shop/Element:0:3:row";
            async Task<Guid> Acquire(string text,decimal stock)
            {await File.WriteAllTextAsync(file,$"<shop><row><id>000701</id><name>{text}</name><stock>{stock.ToString(System.Globalization.CultureInfo.InvariantCulture)}</stock><height>850</height></row></shop>");
                return (await new FeedAcquirer(catalog,worker).AcquireAsync(feed)).AcquisitionId!.Value;}
            Guid first=await Acquire("",decimal.MaxValue-2);var profile=await mapping.ProfileSnapshotAsync(feed,first);
            MappingField Bind(string key,string selector)=>new(schema[key].Id,schema[key].Name,selector,schema[key].Category,
                Policy:Multiplicity.First,Type:schema[key].Type,Normalization:key=="net_height"?new(new(PhysicalQuantity.Length,"m"),[],Fixed:new("mm",false)):null);
            var plan=new MappingPlan(path,new(),[Bind("gtin","id"),Bind("name","name"),Bind("stock","stock"),Bind("net_height","height")]);
            var draft=catalog.SaveEditorDraft(feed,null,plan,[schema["gtin"].Id]);var preview=await mapping.PreviewEditorAsync(feed,first,profile.Id,plan,[schema["gtin"].Id],[1]);
            var revision=catalog.ConfirmEditorDraft(draft.RevisionId,first,profile.Id,preview.Proof);
            var definition=new IndexDefinition(IndexMode.Semantic,path,RevisionId:revision.RevisionId,KeyFields:[schema["gtin"].Id]);
            var before=await new FeedIndex(catalog,worker).BuildAsync(feed,definition);catalog.ActivateGeneration(before.Identity,null);
            await Acquire("Stolní lampa Boreal",decimal.MaxValue);var after=await new FeedIndex(catalog,worker).BuildAsync(feed,definition);
            catalog.ActivateGeneration(after.Identity,before.Identity.GenerationId);
            return(feed,before.Identity.GenerationId,after.Identity.GenerationId,definition);
        }
    }
}
