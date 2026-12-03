using System.Reflection;
using System.Text.Json;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginG4151(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle-=BeginG4151;
        Control.CheckForIllegalCrossThreadCalls=true;
        string path=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_G4151_EVIDENCE")!);
        Directory.CreateDirectory(path);
        try
        {
            var journey=new MappingJourney(app,path);
            await journey.VerifyG4151(app);
            File.WriteAllText(Path.Combine(path,"result.json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Dpi=app.DeviceDpi,Tests=journey.Passed,Images=journey.DpiImages
            },new JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception error)
        {
            File.WriteAllText(Path.Combine(path,"failed.txt"),error.ToString());
            Environment.ExitCode=1;
        }
        finally {if(!app.IsDisposed)app.Close();}
    }

    private sealed partial class MappingJourney
    {
        internal async Task VerifyG4151(MainForm app)
        {
            await OpenShell();
            app.ClientSize=new(1536,930);
            var catalog=_scheduler.Catalog;
            catalog.SetProductSchema(true);
            var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var feedB=Guid.NewGuid();
            var before=await BuildSupplier(_feed,"Ateliér Orion · syntetický",["a-one","a-two"],null);
            var after=await BuildSupplier(_feed,"Ateliér Orion · syntetický",["a-one","a-two"],before);
            await BuildSupplier(feedB,"Studio Boreal · syntetický",["b-one","b-two"],null);

            Click(_screen,"NavigateAnalysis");
            SelectTab(_screen,"AnalyticsWorkspaces","Obohacování dat");
            var fields=Grid(_screen,"EnrichmentFields");
            await Until(()=>fields.Rows.Count>20,"G4.1 schema ready");
            Find<TextBox>(_screen,"EnrichmentInput").Text="EAN\r\n000042\r\n999999";
            Click(_screen,"EnrichmentPreviewRun");
            await Until(()=>Grid(_screen,"EnrichmentPreview").RowCount==2,"G4.1 input loaded");
            var feedOptions=Find<CheckedListBox>(_screen,"EnrichmentFeeds");
            Find<CheckBox>(_screen,"EnrichmentAllFeeds").Checked=false;
            for(int i=0;i<feedOptions.Items.Count;i++)
                feedOptions.SetItemChecked(i,!feedOptions.Items[i]!.ToString()!.StartsWith("Dílna Atlas",StringComparison.Ordinal));
            foreach(DataGridViewRow field in fields.Rows)
            {
                bool gallery=Equals(field.Tag,schema["gallery"].Id);
                field.Cells[0].Value=gallery;
                if(gallery) field.Cells[6].Value=true;
            }
            SelectTab(_screen,"EnrichmentSteps","4 · Strategie");
            var priority=Find<ListBox>(_screen,"EnrichmentPriority");
            priority.SelectedIndex=Enumerable.Range(0,priority.Items.Count).Single(i=>priority.Items[i]!.ToString()!.StartsWith("Studio Boreal",StringComparison.Ordinal));
            while(priority.SelectedIndex>0) Click(_screen,"EnrichmentPriorityUp");
            var strategy=Find<ComboBox>(_screen,"EnrichmentStrategy");
            Choose(strategy,"ManualOnly");
            Click(_screen,"EnrichmentRun");
            var results=Grid(_screen,"EnrichmentResults");
            await Until(()=>results.RowCount==2 && Equals(results.Rows[0].Cells[8].Value,"— ⚠"),
                "manual only marks the missing value and retains the conflict without selecting union");
            await CapturePolish(app,"01-rucni-strategie");
            Passed.Add("G4.1 ManualOnly + Union keeps the conflict visible and leaves the value unselected.");

            Choose(strategy,"SelectedSource");
            for(int i=0;i<feedOptions.Items.Count;i++)
                feedOptions.SetItemChecked(i,feedOptions.Items[i]!.ToString()!.StartsWith("Studio Boreal",StringComparison.Ordinal));
            Click(_screen,"EnrichmentRun");
            await Until(()=>results.Rows.Count==2 && results.Rows[0].Cells[2].Value?.ToString()=="Nalezeno" &&
                results.Rows[0].Cells[4].Value is 1L && results.Rows[1].Cells[2].Value?.ToString()=="Nenalezeno",
                "a single covered supplier proves uniqueness and absence");
            await CapturePolish(app,"05-dolozena-shoda-a-nepritomnost");
            Passed.Add("G4.1 a single covered supplier produces one definite match and one confirmed absence.");
            Find<CheckBox>(_screen,"EnrichmentAllFeeds").Checked=true;
            Click(_screen,"EnrichmentRun");
            await Until(()=>results.Rows.Count==2 && results.Rows[0].Cells[8].Value?.ToString()?.Contains("b-two",StringComparison.Ordinal)==true &&
                results.Rows[1].Cells[2].Value?.ToString()=="Neověřitelné","selected source and unavailable index evidence");
            Check(!results.Rows[0].Cells[8].Value!.ToString()!.Contains("a-one",StringComparison.Ordinal),"selected source is exclusive");
            await CapturePolish(app,"02-jediny-zdroj-a-pokryti");
            Passed.Add("G4.1 exact query proves the selected supplier's unique match. An unavailable source leaves the missing product unverified.");

            string csv=Path.Combine(output,"synthetic-provenance.csv");
            await DriveModal(_screen,"EnrichmentExport","ExportCenterWindow",async form=>
            {
                var columns=Grid(form,"ExportColumns");
                var gallery=columns.Rows.Cast<DataGridViewRow>().Single(r=>Equals(r.Tag,schema["gallery"].Id.ToString()));
                gallery.Cells[2].Value="Původní odkazy";
                gallery.Cells[4].Value=true;
                gallery.Cells[5].Value="Columns";
                gallery.Cells[6].Value="2";
                Choose(Find<ComboBox>(form,"ExportFormat"),"Csv");
                Find<CheckBox>(form,"ExportAdvanced").Checked=true;
                Find<CheckBox>(form,"ExportProvenance").Checked=true;
                Find<TextBox>(form,"ExportPath").Text=csv;
                Click(form,"ExportRun");
                await Until(()=>Find<Label>(form,"ExportStatus").Text.Contains("list Informace",StringComparison.Ordinal),"CSV explicitly rejects XLSX-only metadata");
                Check(!File.Exists(csv),"incompatible profile does not create output");
                Find<CheckBox>(form,"ExportInformation").Checked=false;
                Click(form,"ExportPreviewRun");
                var preview=Grid(form,"ExportPreview");
                await Until(()=>preview.Rows.Count==2,"shared CSV projection appears");
                int first=preview.Columns.Cast<DataGridViewColumn>().Single(c=>c.HeaderText=="Původní odkazy 1").Index;
                Check(Equals(preview.Rows[0].Cells[first].Value,"b-one") && Equals(preview.Rows[0].Cells[first+1].Value,"b-two") &&
                    preview.Columns.Cast<DataGridViewColumn>().Any(c=>c.HeaderText=="Provenance (JSON)"),"raw occurrence columns and inline provenance are projected");
                await CapturePolish(form,"03-nahled-csv");
                Click(form,"ExportRun");
                await Until(()=>File.Exists(csv) && Find<Label>(form,"ExportStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"CSV with provenance published");
                var parsed=TabularInput.Read(await File.ReadAllTextAsync(csv),';',true);
                Check(parsed.Rows[0][first]=="b-one" && parsed.Rows[0][first+1]=="b-two" &&
                    parsed.Rows[0][Array.IndexOf(parsed.Headers,"Provenance (JSON)")]!.Contains("SelectedSource",StringComparison.Ordinal),
                    "physical CSV includes the displayed raw columns and selected-source proof");
                Click(form,"ExportClose");
            });
            Passed.Add("G5.1 preview and written CSV agree on original occurrences. The CSV preserves provenance and rejects the Information sheet before writing.");

            SelectTab(_screen,"AnalyticsWorkspaces","Historie hodnot");
            SelectTab(_screen,"HistoryValueModes","Dvě generace");
            await DriveModal(_screen,"HistoryValueScope","HistoryScopeWindow",async form=>
            {
                Choose(Find<ComboBox>(form,"HistoryFeed"),"Ateliér Orion");
                await Until(()=>Find<ComboBox>(form,"HistoryBefore").Items.Count>=2,"historical pair available");
                foreach(var (control,id) in new[]{("HistoryBefore",before.GenerationId),("HistoryAfter",after.GenerationId)})
                {
                    var box=Find<ComboBox>(form,control);
                    box.SelectedIndex=Enumerable.Range(0,box.Items.Count).Single(i=>box.Items[i]!.ToString()!.Contains(id.ToString()[..8],StringComparison.Ordinal));
                }
                SelectTab(form,"HistoryInventoryTabs","Sledovaná pole");
                var choices=Find<CheckedListBox>(form,"HistoryPairFieldChoices");
                for(int i=0;i<choices.Items.Count;i++)choices.SetItemChecked(i,choices.Items[i]!.ToString()=="Název");
                Click(form,"HistoryAccept");
            });
            Click(_screen,"HistoryValueRun");
            await Until(()=>Find<Label>(_screen,"HistoryValueSummary").Text.Contains("000",StringComparison.Ordinal) ||
                Find<Label>(_screen,"HistoryValueStatus").Text.Contains("Načtené identity",StringComparison.Ordinal),"historical values ready");
            string history=Path.Combine(output,"synthetic-history.xlsx");
            await DriveModal(_screen,"HistoryValueExport","ExportCenterWindow",async form=>
            {
                Click(form,"ExportPreviewRun");
                var preview=Grid(form,"ExportPreview");
                await Until(()=>preview.Rows.Count==1,"historical export preview ready");
                int last=preview.Columns.Count-1;
                Check(preview.Rows[0].Cells[last].Value?.ToString()?.Contains("Truncated",StringComparison.Ordinal)==true,
                    "mandatory history diagnostics identify the shortened name without optional provenance");
                preview.FirstDisplayedScrollingColumnIndex=Math.Max(0,last-1);
                await CapturePolish(form,"04-historicky-export");
                Find<TextBox>(form,"ExportPath").Text=history;
                Click(form,"ExportRun");
                await Until(()=>File.Exists(history) && Find<Label>(form,"ExportStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"historical export completed");
                Check(XlsxInput.Read(history,"Výsledky",true).Rows[0][last]!.Contains("Truncated",StringComparison.Ordinal),"historical workbook retains mandatory diagnostics");
                Click(form,"ExportClose");
            });
            Passed.Add("G5.1 historical preview and workbook expose truncated value evidence without a provenance sheet.");
            app.ShowHome();
            await _module.ShutdownAsync(CancellationToken.None);

            async Task<GenerationIdentity> BuildSupplier(Guid feed,string title,string[] images,GenerationIdentity? previous)
            {
                string file=Path.Combine(_root,feed+".xml");
                string product=previous==null?"Syntetický produkt":new string('x',6000);
                await File.WriteAllTextAsync(file,"<feed><r><e>000042</e><n>"+product+"</n>"+string.Concat(images.Select(i=>"<pic>"+i+"</pic>"))+"</r></feed>");
                catalog.SaveFeed(new(feed,title,[new(Guid.NewGuid(),SourceKind.File,file)],[]));
                Guid acquisition=(await new FeedAcquirer(catalog,worker).AcquireAsync(feed)).AcquisitionId!.Value;
                const string recordPath="/Element:0:4:feed/Element:0:1:r";
                Guid revision;
                if(previous?.RevisionId is Guid oldRevision) revision=oldRevision;
                else
                {
                    var mapper=new FeedMapping(catalog,worker);
                    var profile=await mapper.ProfileSnapshotAsync(feed,acquisition);
                    var plan=new MappingPlan(recordPath,new(),[Bind("gtin","e"),Bind("gallery","pic"),Bind("name","n")]);
                    var draft=catalog.SaveEditorDraft(feed,null,plan,[schema["gtin"].Id]);
                    var preview=await mapper.PreviewEditorAsync(feed,acquisition,profile.Id,plan,[schema["gtin"].Id],[1]);
                    revision=catalog.ConfirmEditorDraft(draft.RevisionId,acquisition,profile.Id,preview.Proof).RevisionId;
                }
                var index=await new FeedIndex(catalog,worker).BuildAsync(feed,new(IndexMode.Semantic,recordPath,RevisionId:revision,KeyFields:[schema["gtin"].Id]));
                catalog.ActivateGeneration(index.Identity,previous?.GenerationId);
                return index.Identity;
            }
            MappingField Bind(string key,string selector)
            {
                var field=schema[key];
                return new(field.Id,field.Name,selector,field.Category,Policy:field.Multiple?Multiplicity.All:Multiplicity.First,Type:field.Type);
            }
        }
    }
}
