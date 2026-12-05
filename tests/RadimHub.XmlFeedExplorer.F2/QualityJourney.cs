using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginQualityJourney(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle-=BeginQualityJourney;
        Control.CheckForIllegalCrossThreadCalls=true;
        string directory=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_G2_EVIDENCE")!);
        try
        {
            var journey=new MappingJourney(app,directory);
            await journey.VerifyQuality(app);
            File.WriteAllText(Path.Combine(directory,"result.json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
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
        internal async Task VerifyQuality(MainForm app)
        {
            await OpenShell();
            app.ClientSize=new(1512,925);
            var catalog=_scheduler.Catalog;
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            Guid third=Guid.NewGuid(), missing=Guid.NewGuid();
            const string key="00000000",single="4006381333931",invalid="00000011";
            await Task.Run(async ()=>
            {
                catalog.SetProductSchema(true);
                var byKey=catalog.ReadSemanticSchema().Fields.ToDictionary(x=>x.Key);
                NewFeed(third,"Studio Vega · osvětlení");
                NewFeed(missing,"Sklad Delta · bez indexu");
                await Seed(_feed,Entry(key,"Stolní lampa Luna","100","850 mm","L-01")+
                    Entry(key,"Stolní lampa Luna · druhý záznam","105","850 mm","L-01")+
                    Entry(single,"Stropní svítidlo Mira","100","850 mm","M-02")+
                    Entry(invalid,"","-4","0 mm","N-03")+Entry("","Bez identifikátoru","15","650 mm","B-04"),false);
                await Seed(_otherFeed,Entry(key,"Stolní lampa Luna","115","85 cm","L-01")+
                    Entry(single,"Stropní svítidlo Mira","110","85 cm","M-02"),false);
                await Seed(third,Entry(single,"Stropní svítidlo Mira","125","850","M-02")+
                    Entry("036000291452"," =Bezpečný text","20","850","V-05"),true);

                void NewFeed(Guid feed,string name)=>catalog.SaveFeed(new(feed,name,
                    [new(Guid.NewGuid(),SourceKind.File,Path.Combine(_root,$"{feed:N}.xml"))],[]));

                async Task Seed(Guid feed,string entries,bool assumed)
                {
                    string file=Path.Combine(_root,$"{feed:N}.xml");
                    await File.WriteAllTextAsync(file,"<feed>"+entries+"</feed>");
                    catalog.SaveFeed(catalog.Load(feed).Definition with {Sources=[new(Guid.NewGuid(),SourceKind.File,file)]});
                    var snapshot=(await new FeedAcquirer(catalog,worker).AcquireAsync(feed)).AcquisitionId!.Value;
                    var mapping=new FeedMapping(catalog,worker);
                    var profile=await mapping.ProfileSnapshotAsync(feed,snapshot);
                    var target=new UnitTarget(PhysicalQuantity.Length,"m");
                    var plan=new MappingPlan("/Element:0:4:feed/Element:0:1:r",new(),[
                        Bind("gtin","e"),Bind("mpn","pn"),Bind("name","n"),Bind("brand","b"),
                        Bind("purchase_price","p"),Bind("currency","c"),
                        Bind("net_height","h",assumed?new(target,[],Fixed:new("mm")):new(target,[new(UnitSourceKind.Inline)],NonNegative:false))]);
                    var draft=catalog.SaveEditorDraft(feed,null,plan,[]);
                    var preview=await mapping.PreviewEditorAsync(feed,snapshot,profile.Id,plan,[],[1]);
                    var confirmed=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,profile.Id,preview.Proof);
                    var index=await new FeedIndex(catalog,worker).BuildAsync(feed,new(IndexMode.Semantic,RevisionId:confirmed.RevisionId));
                    catalog.ActivateGeneration(index.Identity,null);

                    MappingField Bind(string code,string selector,UnitNormalization? normalization=null)
                    {
                        var field=byKey[code];
                        return new(field.Id,field.Name,selector,field.Category,Type:field.Type,Required:field.Required,
                            Policy:Multiplicity.First,Normalization:normalization);
                    }
                }
            });

            Click(_screen,"NavigateAnalysis");
            await DriveModal(_screen,"AnalysisConfigure","AnalysisSettings",dialog=>
            {
                Mark(dialog,"AnalysisFieldChoices","Výška netto");
                Mark(dialog,"AnalysisFieldChoices","Nákupní cena");
                SelectTab(dialog,"AnalysisSettingsTabs","Pravidla porovnání");
                Find<CheckBox>(dialog,"AnalysisAssumedUnits").Checked=true;
                Find<TextBox>(dialog,"AnalysisRelative").Text="20";
                SelectTab(dialog,"AnalysisSettingsTabs","Ceny");
                Find<TextBox>(dialog,"AnalysisAssumeTax").Text="netto";
                Find<TextBox>(dialog,"AnalysisAssumeQuantity").Text="1 ks";
                Click(dialog,"AnalysisUseSettings");
                return Task.CompletedTask;
            });
            var comparison=Grid(_screen,"AnalysisResults");
            await Until(()=>Find<Button>(_screen,"AnalysisRun").Enabled,"comparison configured");
            Click(_screen,"AnalysisRun");
            await Until(()=>HasRow(comparison,0,single) && Find<Button>(_screen,"AnalysisRun").Enabled,"comparison published");
            var shared=Select(comparison,0,single);
            Check(shared.Cells[5].Value?.ToString()=="0" && shared.Cells[6].Value?.ToString()?.Contains("Neúplné · podmíněné")==true,
                "group tolerance, completeness and conditional badge");
            Click(_screen,"AnalysisOpen");
            var values=Grid(_screen,"AnalysisValues");
            await Until(()=>values.RowCount==8 && Find<Button>(_screen,"AnalysisRun").Enabled,"comparison detail");
            SelectTab(_screen,"AnalysisDetailTabs","Hodnoty");
            Check(values.Rows.Cast<DataGridViewRow>().Any(r=>r.Cells[6].Value?.ToString()?.Contains("podmíněné porovnání")==true &&
                r.Cells[6].Value?.ToString()?.Contains("Deklarovaná")==true),"conditional comparison retains verified provenance");
            comparison.FirstDisplayedScrollingRowIndex=0;
            await CapturePolish(app,"01-porovnani");
            Choose(Find<ComboBox>(_screen,"AnalysisFilter"),"Bez zjištěných rozdílů");
            Click(_screen,"AnalysisApply");
            await Until(()=>comparison.RowCount==0 && Find<Button>(_screen,"AnalysisRun").Enabled,"partial and conditional excluded from confirmed matches");
            Passed.Add("G1.1 symmetric 20% tolerance, individual provenance, conditional comparison and incomplete coverage filter");

            SelectTab(_screen,"AnalyticsWorkspaces","Duplicity");
            await DriveModal(_screen,"DuplicatesScope","DuplicatesScopeWindow",dialog=>
            {
                Find<CheckBox>(dialog,"DuplicatesAllFeeds").Checked=false;
                Mark(dialog,"DuplicatesGroupChoices","Ukázkové zdroje");
                Mark(dialog,"DuplicatesFeedChoices","Studio Vega");
                Mark(dialog,"DuplicatesFeedChoices","Sklad Delta");
                Click(dialog,"DuplicatesSaveScope");
                return Task.CompletedTask;
            });
            await Until(()=>Find<Button>(_screen,"DuplicatesRun").Enabled,"duplicate scope saved");
            Click(_screen,"DuplicatesRun");
            var groups=Grid(_screen,"DuplicatesGroups");
            await Until(()=>HasRow(groups,0,key) && groups.RowCount==1 && Find<Button>(_screen,"DuplicatesRun").Enabled,"internal duplicate groups");
            await CapturePolish(app,"02-duplicity");
            var within=Select(groups,0,key);
            Check(within.Cells[2].Value?.ToString()=="2","two duplicates in Orion");
            Click(_screen,"DuplicatesOpen");
            var members=Grid(_screen,"DuplicatesMembers");
            await Until(()=>members.RowCount==2 && Find<Button>(_screen,"DuplicatesRun").Enabled,"all concrete records in group");
            Check(members.Rows.Cast<DataGridViewRow>().Select(r=>r.Cells[3].Value?.ToString()).Distinct().Count()==2,"different record occurrences");
            await CapturePolish(app,"03-clenove-skupiny");
            Choose(Find<ComboBox>(_screen,"DuplicatesKind"),"Napříč feedy");
            Click(_screen,"DuplicatesFilter");
            await Until(()=>groups.RowCount==2 && Find<Button>(_screen,"DuplicatesRun").Enabled,"cross-feed matches published");
            var cross=Select(groups,0,key);
            Check(cross.Cells[2].Value?.ToString()=="3" && cross.Cells[3].Value?.ToString()=="2","three matching records in two feeds");
            groups.ClearSelection();groups.CurrentCell=cross.Cells[0];cross.Cells[0].Selected=true;
            Clipboard.Clear();
            Click(_screen,"DuplicatesCopy");
            await Until(()=>Clipboard.GetDataObject()?.GetDataPresent(XmlSpreadsheet,false)==true,"typed duplicate clipboard");
            Check(SpreadsheetRows(ReadClipboard().Xml).Single().Single()==("String",key),"GTIN with leading zeros copied as string");
            Passed.Add("Combined feed and group scope, within-feed duplicates, cross-feed matches, exact members and typed identity copy");

            SelectTab(_screen,"AnalyticsWorkspaces","Kvalita dat");
            await DriveModal(_screen,"QualityRules","QualityRuleManager",async manager=>
            {
                var grid=Grid(manager,"QualityRuleList");
                var keep=new[]{"GTIN","Název produktu","Výška netto","Nákupní cena"};
                for(int i=0;i<grid.RowCount;i++)
                {
                    var row=grid.Rows[i];
                    if(Equals(row.Cells[0].Value,"Ano") && !keep.Any(n=>row.Cells[1].Value!.ToString()!.StartsWith(n,StringComparison.Ordinal)))
                    {SelectRow(grid,i);Click(manager,"QualityRuleToggle");}
                }
                await DriveModal(manager,"QualityRuleCreate","QualityRuleEditor",async editor=>
                {
                    Find<TextBox>(editor,"QualityRuleName").Text="Název bez okrajových mezer";
                    Choose(Find<ComboBox>(editor,"QualityRuleField1"),"Název");
                    Find<CheckBox>(editor,"QualityRuleRaw").Checked=true;
                    SelectTab(editor,"QualityRuleEditorTabs","Parametry");
                    Find<CheckBox>(editor,"QualityRuleSpaces").Checked=true;
                    SelectTab(editor,"QualityRuleEditorTabs","Pravidlo");
                    await CapturePolish(editor,"04-editor-pravidla");
                    Click(editor,"QualityRuleSave");
                });
                Check(HasRow(grid,1,"Název bez okrajových mezer"),"custom rule listed");
                Click(manager,"QualityRulesSave");
            });
            await Until(()=>Find<Button>(_screen,"QualityRun").Enabled,"rules persisted");
            Click(_screen,"QualityRun");
            var findings=Grid(_screen,"QualityFindings");
            await Until(()=>findings.RowCount>0 && Find<Button>(_screen,"QualityRun").Enabled,"quality findings visible");
            Check(HasRow(findings,6,"Nesprávná kontrolní číslice") && (HasRow(findings,6,"Prázdná hodnota") || HasRow(findings,6,"Hodnota chybí")) &&
                HasRow(findings,6,"Hodnota není kladná") && HasRow(findings,0,"Nevyhodnotitelné"),"GTIN, completeness, logistics and unavailable findings");
            SelectTab(_screen,"QualityResults","Souhrn");
            Check(Grid(_screen,"QualityBreakdown").RowCount==4,"aggregate by feed including unavailable coverage");
            await CapturePolish(app,"05-souhrn-kvality");
            SelectTab(_screen,"QualityResults","Nálezy");
            await Until(()=>Find<Button>(_screen,"QualityFilter").Enabled,"findings controls enabled");
            Choose(Find<ComboBox>(_screen,"QualityCertaintyFilter"),"Doložené");
            Click(_screen,"QualityFilter");
            await Until(()=>findings.RowCount>0 && Find<Button>(_screen,"QualityRun").Enabled,"global certainty filter loaded");
            Check(findings.Rows.Cast<DataGridViewRow>().All(r=>Equals(r.Cells[0].Value,"Doložené")),"global certainty filter");
            var formula=Select(findings,6,"Okrajové mezery");
            findings.ClearSelection();findings.CurrentCell=formula.Cells[7];formula.Cells[7].Selected=true;
            Clipboard.Clear();
            Click(_screen,"QualityCopy");
            await Until(()=>Clipboard.GetDataObject()?.GetDataPresent(XmlSpreadsheet,false)==true,"typed finding clipboard");
            Check(SpreadsheetRows(ReadClipboard().Xml).Single().Single()==("String"," =Bezpečný text") &&
                Clipboard.GetText().Contains("[Text]",StringComparison.Ordinal),"formula-like finding remains safe text");
            Select(findings,6,"Nesprávná kontrolní číslice");
            await CapturePolish(app,"06-nalezy");
            await DriveModal(_screen,"QualityOpen","QualityRecordWindow",async dialog=>
            {
                await Until(()=>HasRow(Grid(dialog,"SearchDetailValues"),3,invalid),"quality finding pins exact product");
                Click(dialog,"QualityCloseRecord");
            });
            await Until(()=>Find<Button>(_screen,"QualityRun").Enabled,"record detail drained");
            app.SetTheme(HubTheme.Dark);
            SelectTab(_screen,"QualityResults","Pokrytí");
            Check(HasRow(Grid(_screen,"QualityCoverage"),1,"Bez záznamového indexu"),"unindexed feed visible in coverage");
            await CapturePolish(app,"07-pokryti-tmavy-motiv");
            Click(_screen,"QualityRun");
            Click(_screen,"QualityCancel");
            await Until(()=>Find<Button>(_screen,"QualityRun").Enabled &&
                Find<Label>(_screen,"QualityStatus").Text.Contains("zrušena",StringComparison.Ordinal),"quality cancellation drained");
            Click(_screen,"QualityRun");
            await _module.ShutdownAsync(CancellationToken.None);
            // Since SPB-07D.5.2 the shutdown retires the module's catalog instance (CatalogRetired); the stored pins are read
            // through a fresh instance over the same catalog.
            var stored=new FeedCatalog(new RadimHub.Core.HubPaths(_root).ModuleDirectory("XmlFeedExplorer"));
            Check(stored.ReadStorage(_feed).Pinned==0 && stored.ReadStorage(_otherFeed).Pinned==0 &&
                stored.ReadStorage(third).Pinned==0,"all analytical tabs release pins on shutdown");
            string config=Directory.EnumerateFiles(_root,"workspace.json",SearchOption.AllDirectories).Single();
            using var json=JsonDocument.Parse(await File.ReadAllTextAsync(config));
            var prefs=json.RootElement.GetProperty("layout").GetProperty("Analytics");
            using var typed=JsonDocument.Parse(prefs.GetProperty("Rules").GetString()!);
            Check(prefs.GetProperty("Duplicates").GetProperty("Scope").GetProperty("Groups").GetArrayLength()==1 &&
                typed.RootElement.GetProperty("Rules").EnumerateArray().Any(r=>r.GetProperty("Name").GetString()=="Název bez okrajových mezer" &&
                    r.GetProperty("Enabled").GetBoolean()),"selections and stable custom rule written to isolated settings");
            Check(!Directory.EnumerateDirectories(_root,"analysis",SearchOption.AllDirectories).SelectMany(Directory.EnumerateFileSystemEntries).Any(),
                "analytic stores released");
            Passed.Add("Active and custom rules, GTIN, completeness, logistics, certainty filter, exact product detail, themes, persistence, cancellation and shutdown");

            static string Entry(string e,string n,string p,string h,string pn)=>
                $"<r><e>{e}</e><n>{n}</n><p>{p}</p><h>{h}</h><pn>{pn}</pn><c>CZK</c><b>Orion</b></r>";
        }
    }
}
