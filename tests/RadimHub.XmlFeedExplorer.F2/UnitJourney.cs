using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginUnitJourney(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } app) return;
        Application.Idle-=BeginUnitJourney;
        Control.CheckForIllegalCrossThreadCalls=true;
        string output=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_F61_EVIDENCE")!);
        Directory.CreateDirectory(output);
        try
        {
            var journey=new MappingJourney(app,output);
            await journey.VerifyUnits(app);
            File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Tests=journey.Passed,Images=journey.DpiImages
            },new JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception error)
        {
            File.WriteAllText(Path.Combine(output,"failed.txt"),error.ToString());
            Environment.ExitCode=1;
        }
        finally { if(!app.IsDisposed) app.Close(); }
    }

    private sealed partial class MappingJourney
    {
        public async Task VerifyUnits(MainForm app)
        {
            await OpenShell();
            app.WindowState=FormWindowState.Normal;
            app.Location=new(12,12);
            app.ClientSize=new(1500,875);
            var catalog=_scheduler.Catalog;
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            await Task.Run(()=>catalog.SetProductSchema(true));
            Click(_screen,"NavigateLibrary");
            Click(_screen,"NavigateMapping");
            SelectTab(_screen,"MappingTabs","Sémantické schéma");
            var groups=Grid(_screen,"MappingSchemaGroups");
            await Until(()=>groups.RowCount==10,"semantic groups");
            Select(groups,0,"Logistika NETTO");
            var schemaGrid=Grid(_screen,"MappingSchemaFields");
            await Until(()=>HasRow(schemaGrid,0,"Šířka netto"),"physical field in schema");
            Select(schemaGrid,0,"Šířka netto");
            var width=catalog.ReadSemanticSchema().Fields.Single(f=>f.Key=="net_width");
            await DriveModal(_screen,"MappingEditField","MappingSemanticFieldDialog",form=>
            {
                var choice=Find<ComboBox>(form,"SemanticTargetUnit");
                Check(choice.SelectedItem?.ToString()=="m" && choice.Items.Cast<object>().All(i=>i.ToString()!="kg"),"compatible target units");
                Choose(choice,"cm");
                choice.SelectedIndex=Enumerable.Range(0,choice.Items.Count).Single(i=>choice.Items[i]?.ToString()=="m");
                Click(form,"MappingDialogApply");
                return Task.CompletedTask;
            });
            Check(catalog.ReadSemanticSchema().Fields.Single(f=>f.Key=="net_width").Id==width.Id,"same semantic identity");
            Passed.Add("Selected compatible target in shared semantic schema");

            const string row="/Element:0:4:feed/Element:0:1:r";
            const string firstXml="""
                <feed><r id="000301"><WIDTH>850</WIDTH><WEIGHT unit="g">1500</WEIGHT><DIMENSIONS>850 x 600 x 550 mm</DIMENSIONS></r>
                <r id="000302"><WIDTH>900</WIDTH><WEIGHT unit="kg">1500 g</WEIGHT><DIMENSIONS>900 x 600 x 550 mm</DIMENSIONS></r></feed>
                """;
            const string secondXml="""
                <feed><r id="000501"><WIDTH>85</WIDTH><WEIGHT unit="kg">1.5</WEIGHT><DIMENSIONS>85 × 60 × 55 cm</DIMENSIONS></r></feed>
                """;
            string second=Path.Combine(_root,"rozmery-cm.xml");
            await File.WriteAllTextAsync(_fixture,firstXml);
            await File.WriteAllTextAsync(second,secondXml);
            var schema=catalog.ReadSemanticSchema();
            var mass=schema.Fields.Single(f=>f.Key=="net_weight");
            var depth=schema.Fields.Single(f=>f.Key=="net_depth");
            var gtin=schema.Fields.Single(f=>f.Key=="gtin");
            await Task.Run(async ()=>
            {
                var other=catalog.Load(_otherFeed).Definition;
                catalog.SaveFeed(other with {Sources=[new(Guid.NewGuid(),SourceKind.File,second)]});
                await Prepare(_feed,null,null,null);
                await Prepare(_otherFeed,new(width.EffectiveTarget!,[],Fixed:new("cm",true)),
                    new(mass.EffectiveTarget!,[new(UnitSourceKind.ValueContext,"@unit")]),
                    new(depth.EffectiveTarget!,[new(UnitSourceKind.Inline)],
                        Split:new("×",[DimensionAxis.Height,DimensionAxis.Width,DimensionAxis.Depth],2,DimensionUnits.Shared)));
            });

            SelectTab(_screen,"MappingTabs","Mapovací profily");
            Click(_screen,"NavigateMapping");
            var feeds=Grid(_screen,"MappingFeeds");
            await Until(()=>feeds.RowCount==2 && feeds.Rows.Cast<DataGridViewRow>().All(r=>r.Cells[2].Value?.ToString()?.Contains("Koncept")==true),
                "mapping drafts loaded");
            Select(feeds,0,"Ateliér Orion · svítidla");
            await DriveModal(_screen,"MappingOpenEditor","MappingEditor",async editor=>
            {
                await Until(()=>Find<Button>(editor,"MappingRunPreview").Enabled,"first draft ready");
                await Binding(editor,"Šířka netto",async form=>
                {
                    Choose(Find<ComboBox>(form,"UnitMode"),"Pevná jednotka");
                    Choose(Find<ComboBox>(form,"UnitManualChoice"),"mm");
                    await CapturePolish(form,"01-pevna-predpokladana-jednotka");
                });
                await Binding(editor,"Hmotnost netto",async form=>
                {
                    Choose(Find<ComboBox>(form,"UnitMode"),"Deklarace z XML");
                    await AddRule(form,"Od elementu hodnoty",async dialog=>
                    {
                        Check(Find<TextBox>(dialog,"UnitSourcePath").Text=="@unit","per element attribute selector");
                        await CapturePolish(dialog,"02-deklarace-z-atributu");
                    });
                    await AddRule(form,"Přípona v hodnotě");
                });
                await Binding(editor,"Hloubka netto",async form=>
                {
                    Choose(Find<ComboBox>(form,"UnitMode"),"Deklarace z XML");
                    await AddRule(form,"Přípona v hodnotě");
                    await DriveModal(form,"UnitDimensions","UnitDimensionsDialog",async dialog=>
                    {
                        Find<CheckBox>(dialog,"UnitSplitEnabled").Checked=true;
                        Find<NumericUpDown>(dialog,"UnitDimensionIndex").Value=3;
                        await CapturePolish(dialog,"03-kombinovane-rozmery");
                        Click(dialog,"UnitDimensionApply");
                    });
                });
                var preview=Grid(editor,"MappingPreviewRows");
                Click(editor,"MappingRunPreview");
                await Until(()=>preview.RowCount==8,"first preview");
                Check(!Find<Button>(editor,"MappingConfirm").Enabled &&
                    preview.Rows.Cast<DataGridViewRow>().Any(r=>r.Cells[5].Value?.ToString()?.Contains("odporují")==true),
                    "conflict blocks proof");
                var split=Find<SplitContainer>(editor,"MappingEditorResults");
                split.SplitterDistance=split.Panel1MinSize;
                SelectRow(preview,preview.Rows.Cast<DataGridViewRow>().Single(r=>r.Cells[5].Value?.ToString()?.Contains("odporují")==true).Index);
                await CapturePolish(editor,"04-nahled-prevodu-a-konfliktu");
                await Binding(editor,"Hmotnost netto",form=>
                {
                    Choose(Find<ComboBox>(form,"UnitMode"),"Ručně přepsat deklaraci");
                    Choose(Find<ComboBox>(form,"UnitManualChoice"),"g");
                    Find<CheckBox>(form,"UnitManualVerified").Checked=true;
                    return Task.CompletedTask;
                });
                await ConfirmRevision(editor,_feed,8);
            });
            await Until(()=>feeds.Rows.Cast<DataGridViewRow>().Any(r=>r.Cells[0].Value?.ToString()?.StartsWith("Dílna Atlas")==true),
                "second profile");
            Select(feeds,0,"Dílna Atlas · doplňky");
            await DriveModal(_screen,"MappingOpenEditor","MappingEditor",async editor=>
            {
                await Until(()=>Find<Button>(editor,"MappingRunPreview").Enabled,"second draft ready");
                await ConfirmRevision(editor,_otherFeed,4);
            });
            Passed.Add("Configured fixed, contextual and combined values in editor; conflict blocked proof until explicit override");

            var suppliers=new[]{(_feed,"Ateliér Orion · svítidla"),(_otherFeed,"Dílna Atlas · doplňky")};
            var mapping=Descendants(_screen).Single(c=>c.GetType().Name=="MappingSection");
            foreach(var (feed,name) in suppliers)
            {
                await Until(()=>Field<Task>(mapping,"_action").IsCompleted,"mapping action finished");
                Select(feeds,0,name);
                var configure=Answer("Nastavení aktualizační politiky",6);
                await DriveModal(_screen,"MappingRevisions","MappingRevisionHistory",dialog=>
                {
                    Click(dialog,"MappingUseRevision");
                    return Task.CompletedTask;
                });
                await configure;
                await Until(()=>catalog.GetUpdatePolicy(feed).Definition.Mode==IndexMode.Semantic,"confirmed revision selected for indexing");
            }
            Click(_screen,"NavigateLibrary");
            var library=Grid(_screen,"FeedLibraryGrid");
            var librarySection=Descendants(_screen).Single(c=>c.GetType().Name=="LibrarySection");
            await Until(()=>Field<FeedLibrary>(librarySection,"_library")?.Feeds is {Length:2} loaded &&
                loaded.All(f=>f.IndexReady && f.Policy.Definition.Mode==IndexMode.Semantic && f.Snapshot!=null),
                "library loaded both policies and snapshots");
            var selectedMenu=library.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item=>item.Text=="Vybrané feedy");
            foreach(var (feed,name) in suppliers)
            {
                SelectByName(library,name);
                selectedMenu.DropDownItems["RunReindex"]!.PerformClick();
                await Until(()=>catalog.UpdateHistory(feed).Any(a=>a.Operation==UpdateOperation.Reindex &&
                    a.State==UpdateState.Current && a.ResultGeneration!=null),"semantic index activated after library operation");
            }
            app.SetTheme(HubTheme.Dark);
            Click(_screen,"NavigateSearch");
            var target=Find<ComboBox>(_screen,"SearchTarget");
            await Until(()=>target.Items.Cast<object>().Any(o=>o.ToString()=="Hmotnost netto"),"search normalized field");
            Choose(target,"Hmotnost netto");
            Find<CheckBox>(_screen,"SearchInterpreted").Checked=true;
            Find<TextBox>(_screen,"SearchText").Text="1.5";
            Click(_screen,"SearchRun");
            var hits=Grid(_screen,"SearchResults");
            await Until(()=>hits.RowCount==3 && Find<Button>(_screen,"SearchWindow").Enabled,"same normalized value from both suppliers");
            var secondRecord=hits.Rows.Cast<DataGridViewRow>().Single(r=>r.Cells[1].Value?.ToString()=="000302");
            SelectRow(hits,secondRecord.Index);
            await DriveModal(_screen,"SearchWindow","SearchRecordWindow",async dialog=>
            {
                var details=Grid(dialog,"SearchDetailValues");
                await Until(()=>HasRow(details,3,"1.5"),"indexed semantic value");
                var massRow=details.Rows.Cast<DataGridViewRow>().Single(r=>Equals(r.Cells[1].Value,"Hmotnost netto"));
                Check(Equals(massRow.Cells[2].Value,"1500 g") && Equals(massRow.Cells[4].Value,"kg") &&
                    massRow.Cells[5].Value?.ToString()?.Contains("Ručně přepsaná")==true,"indexed raw pair and provenance");
                details.CurrentCell=massRow.Cells[3];
                await CapturePolish(dialog,"05-normalizovany-semanticky-detail");
                Clipboard.Clear();
                Click(dialog,"SearchCopyValue");
                await Until(()=>Clipboard.GetDataObject()?.GetDataPresent(XmlSpreadsheet,false)==true,"typed copy published");
                Check(SpreadsheetRows(ReadClipboard().Xml).Single().Single()==("Number","1.5"),"normalized copy remains a safe typed number");
                Click(dialog,"SearchCloseWindow");
            });
            Passed.Add("Confirmed and indexed two feeds, searched normalized number, showed provenance and copied typed value");

            async Task Prepare(Guid feed,UnitNormalization? widthUnit,UnitNormalization? massUnit,UnitNormalization? depthUnit)
            {
                var receipt=await new FeedAcquirer(catalog,worker).AcquireAsync(feed);
                await new FeedMapping(catalog,worker).ProfileSnapshotAsync(feed,receipt.AcquisitionId!.Value);
                catalog.SaveEditorDraft(feed,null,new(row,new(),
                    [Map(gtin,"@id",null),Map(width,"WIDTH",widthUnit),Map(mass,"WEIGHT",massUnit),Map(depth,"DIMENSIONS",depthUnit)]),[]);
            }

            static MappingField Map(SemanticField field,string selector,UnitNormalization? units)=>
                new(field.Id,field.Name,selector,field.Category,Required:field.Required,
                    Policy:Multiplicity.ExactlyOne,Type:field.Type,Normalization:units);

            async Task ConfirmRevision(Form editor,Guid feed,int expected)
            {
                Click(editor,"MappingRunPreview");
                await Until(()=>Grid(editor,"MappingPreviewRows").RowCount==expected &&
                    Find<Button>(editor,"MappingConfirm").Enabled,"successful isolated preview");
                var approve=Answer("Potvrzení mapování",6);
                Click(editor,"MappingConfirm");
                await approve;
                await Until(()=>catalog.Revisions(feed).Any(r=>r.Confirmed!=null),"confirmed unit mapping");
                Click(editor,"MappingCloseEditor");
            }
        }

        private static async Task Binding(Form editor,string field,Func<Form,Task> change)
        {
            Select(Grid(editor,"MappingTargets"),1,field);
            await DriveModal(editor,"MappingEditBinding","MappingBindingDialog",async form=>
            {
                SelectTab(form,"MappingBindingTabs","Normalizace jednotek");
                await change(form);
                Click(form,"MappingBindingApply");
            });
        }

        private static Task AddRule(Form parent,string source,Func<Form,Task>? check=null)=>
            DriveModal(parent,"UnitAddSource","UnitSourceDialog",async dialog=>
            {
                Choose(Find<ComboBox>(dialog,"UnitSourceKind"),source);
                if(check!=null) await check(dialog);
                Click(dialog,"UnitSourceApply");
            });
    }
}
