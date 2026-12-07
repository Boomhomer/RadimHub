using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginStructureJourney(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle-=BeginStructureJourney;
        Control.CheckForIllegalCrossThreadCalls=true;
        string directory=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_G31_EVIDENCE")!);
        try
        {
            var journey=new MappingJourney(app,directory);
            await journey.VerifyStructureMonitor(app);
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
        internal async Task VerifyStructureMonitor(MainForm app)
        {
            await OpenShell();
            app.ClientSize=new(1536,932);
            var catalog=_scheduler.Catalog;
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var prepared=await Task.Run(async ()=>
            {
                catalog.SetProductSchema(true);
                var fields=catalog.ReadSemanticSchema().Fields.ToDictionary(x=>x.Key);
                var registered=catalog.Load(_feed).Definition;
                string source=registered.Sources[0].Location;
                await File.WriteAllTextAsync(source,MonitorXml(false));
                var acquire=new FeedAcquirer(catalog,worker);
                var snapshot=(await acquire.AcquireAsync(_feed)).AcquisitionId!.Value;
                var mapping=new FeedMapping(catalog,worker);
                var profile=await mapping.ProfileSnapshotAsync(_feed,snapshot);
                var plan=new MappingPlan("/Element:0:4:shop/Element:0:3:row",new(),
                    [Bind("gtin","id"),Bind("name","name"),Bind("purchase_price","price",true),Bind("net_height","height")]);
                Guid[] keys=[fields["gtin"].Id];
                var draft=catalog.SaveEditorDraft(_feed,null,plan,keys);
                var preview=await mapping.PreviewEditorAsync(_feed,snapshot,profile.Id,plan,keys,[1]);
                var confirmed=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,profile.Id,preview.Proof!);
                var definition=new IndexDefinition(IndexMode.Semantic,RevisionId:confirmed.RevisionId,KeyFields:keys);
                var generation=await new FeedIndex(catalog,worker).BuildAsync(_feed,definition);
                catalog.ObserveGeneration(generation.Identity.GenerationId);
                catalog.ActivateGeneration(generation.Identity,null);
                catalog.SaveUpdatePolicy(_feed,new(definition));
                return (confirmed,source,generation.Identity.GenerationId);

                MappingField Bind(string key,string selector,bool required=false)
                {
                    var field=fields[key];
                    return new(field.Id,field.Name,selector,field.Category,Required:required,Policy:Multiplicity.First,Type:field.Type);
                }
            });

            Click(_screen,"NavigateAnalysis");
            SelectTab(_screen,"AnalyticsWorkspaces","Kvalita dat");
            await DriveModal(_screen,"QualityRules","QualityRuleManager",async manager=>
            {
                var rules=Grid(manager,"QualityRuleList");
                for(int i=0;i<rules.RowCount;i++)
                {
                    var row=rules.Rows[i];
                    if(Equals(row.Cells[0].Value,"Ano") && !row.Cells[1].Value!.ToString()!.StartsWith("Výška netto",StringComparison.Ordinal))
                    {SelectRow(rules,row.Index);Click(manager,"QualityRuleToggle");}
                }
                int height=rules.Rows.Cast<DataGridViewRow>().Single(r=>r.Cells[1].Value?.ToString()?.StartsWith("Výška netto",StringComparison.Ordinal)==true).Index;
                SelectRow(rules,height);
                await DriveModal(manager,"QualityRuleEdit","QualityRuleEditor",editor=>
                {
                    SelectTab(editor,"QualityRuleEditorTabs","Parametry");
                    Find<CheckBox>(editor,"QualityRuleHistorical").Checked=true;
                    Click(editor,"QualityRuleSave");
                    return Task.CompletedTask;
                });
                await DriveModal(manager,"QualityRuleCreate","QualityRuleEditor",editor=>
                {
                    Find<TextBox>(editor,"QualityRuleName").Text="Nevhodný číselný rozsah";
                    Choose(Find<ComboBox>(editor,"QualityRuleField1"),"Název");
                    Choose(Find<ComboBox>(editor,"QualityRuleKind"),"Číselná kontrola");
                    var field=Find<ComboBox>(editor,"QualityRuleField1");
                    Check(field.SelectedItem?.ToString()?.Contains("nekompatibilní",StringComparison.Ordinal)==true &&
                        !field.Items.Cast<object>().Any(x=>x.ToString()=="Název"),"numeric field selector keeps an invalid legacy selection visibly marked");
                    Click(editor,"QualityRuleSave");
                    Check(editor.Visible && Descendants(editor).OfType<Label>().Any(l=>l.Text=="Zvolte číselné sémantické pole."),
                        "editor rejects text bound to a numeric range");
                    Click(editor,"QualityDialogCancel");
                    return Task.CompletedTask;
                });
                await DriveModal(manager,"QualityRuleCreate","QualityRuleEditor",editor=>
                {
                    Find<TextBox>(editor,"QualityRuleName").Text="Délka názvu produktu";
                    Choose(Find<ComboBox>(editor,"QualityRuleKind"),"Maximální délka");
                    Choose(Find<ComboBox>(editor,"QualityRuleField1"),"Název");
                    SelectTab(editor,"QualityRuleEditorTabs","Parametry");
                    Find<TextBox>(editor,"QualityRuleLength").Text="50";
                    Click(editor,"QualityRuleSave");
                    return Task.CompletedTask;
                });
                Click(manager,"QualityRulesSave");
            });
            await Until(()=>Find<Button>(_screen,"QualityRun").Enabled,"G2.1 saved rules");
            Click(_screen,"QualityRun");
            var findings=Grid(_screen,"QualityFindings");
            await Until(()=>HasRow(findings,0,"Podmíněné") && Find<Button>(_screen,"QualityRun").Enabled,"G2.1 conditional historical finding");
            var cut=Select(findings,4,"Délka názvu produktu");
            Check(cut.Cells[7].Value?.ToString()?.StartsWith("⟨zkráceno⟩",StringComparison.Ordinal)==true &&
                Equals(cut.Cells[0].Value,"Doložené"),"retained evidence is visibly truncated and rule outcome remains proven");
            findings.ClearSelection();findings.CurrentCell=cut.Cells[7];cut.Cells[7].Selected=true;
            Clipboard.Clear();
            Click(_screen,"QualityCopy");
            await Until(()=>Clipboard.GetDataObject()?.GetDataPresent(XmlSpreadsheet,false)==true,"marked evidence in typed clipboard");
            Check(SpreadsheetRows(ReadClipboard().Xml).Single().Single().Value.StartsWith("⟨zkráceno⟩",StringComparison.Ordinal) &&
                Find<Label>(_screen,"QualityStatus").Text.Contains("neúplné",StringComparison.Ordinal),"clipboard carries the bounded evidence marker");
            Check(Find<Label>(_screen,"QualitySummary").Text.Contains("dostupné 2",StringComparison.Ordinal),"summary reconciles with two accessible findings");
            Select(findings,6,"Hodnota není kladná");
            await Until(()=>Find<Label>(_screen,"QualityDetail").Text.Contains("Historická hodnota bez doloženého převodu",StringComparison.Ordinal),
                "historical proof context shown");
            await CapturePolish(app,"01-kvalita-dat");
            Passed.Add("G2.1 historical opt-in and conditional finding, numeric rule validation, exact available counts and typed marked evidence");

            await File.WriteAllTextAsync(prepared.source,MonitorXml(true));
            var job=_scheduler.Enqueue(new([_feed]),UpdateOperation.IfChanged).Single();
            var updated=await job.Completion;
            Check(updated.State==UpdateState.Review && updated.Acquisition!=null && updated.Profile!=null &&
                catalog.ActiveGeneration(_feed)==prepared.GenerationId,"confirmed mapping causes review while prior generation remains active");
            var critical=catalog.ReadStructureEvents(new(new([_feed]),Importance:StructureImportance.Critical)).Rows.Single(e=>
                e.Kind==StructureChangeKind.ElementRemoved && e.Before?.EndsWith(":5:price",StringComparison.Ordinal)==true);
            long pending=catalog.ReadStructureMonitorSummary(new(new([_feed]))).Unreviewed;

            Click(_screen,"NavigateLibrary");
            var library=Grid(_screen,"FeedLibraryGrid");
            int stateColumn=library.Columns["structure-changes"]!.Index;
            await Until(()=>library.Rows.Cast<DataGridViewRow>().Any(row=>row.Cells[stateColumn].Value?.ToString()?.Contains("Kritická",StringComparison.Ordinal)==true),
                "library indicates unreviewed critical structural change");
            Select(library,1,"Ateliér Orion · svítidla");
            await CapturePolish(app,"02-knihovna");
            Click(_screen,"NavigateOverview");
            await Until(()=>Find<Label>(_screen,"OverviewStructureSummary").Text.Contains("Kritické 1",StringComparison.Ordinal),
                "overview publishes pending and critical counts");
            CountPending(pending);
            await CapturePolish(app,"03-prehled");
            ActivateLink(Find<LinkLabel>(_screen,"OverviewStructureSummary"));
            var events=Grid(_screen,"StructureEvents");
            await Until(()=>events.RowCount==pending && Find<Button>(_screen,"StructureApply").Enabled,"all pending events from overview");
            // Fronta práce v Přehledu: kandidát čekající na kontrolu blokuje aktivaci, proto má přednost před kritickou změnou struktury.
            Click(_screen,"NavigateOverview");
            int queued=-1;
            await Until(()=>(queued=Enumerable.Range(0,Find<TableLayoutPanel>(_screen,"OverviewAttention").RowCount).FirstOrDefault(row=>
                Descendants(_screen).OfType<Label>().Any(label=>label.Name==$"OverviewAttentionFeed{row}" && label.Text=="Ateliér Orion · svítidla"),-1))>=0,
                "reviewed feed in overview work queue");
            Check(Find<Label>(_screen,$"OverviewAttentionReason{queued}").Text.StartsWith("Výsledek aktualizace čeká na kontrolu",StringComparison.Ordinal) &&
                Find<Button>(_screen,$"OverviewAttentionAction{queued}").Text=="Zkontrolovat",
                "review outranks critical structure change: "+Find<Label>(_screen,$"OverviewAttentionReason{queued}").Text);
            await DriveModal(()=>Click(_screen,$"OverviewAttentionAction{queued}"),"FeedDetails",dialog=>
            {
                Check(Find<TabControl>(dialog,"FeedDetailTabs").SelectedTab?.Text=="Aktualizace" && Find<Button>(dialog,"RejectReview").Visible,
                    "review step opens the candidate decision");
                Click(dialog,"CloseFeedDetail");
                return Task.CompletedTask;
            });
            Click(_screen,"NavigateAnalysis");
            await Until(()=>events.RowCount==pending,"structure monitor again");
            Passed.Add("Overview work queue puts the pending review first and opens the candidate decision");
            Click(_screen,"NavigateLibrary");
            await Until(()=>library.RowCount>=2 && Find<Button>(_screen,"LibraryStructure").Enabled,"library feed selection");
            Select(library,1,"Ateliér Orion · svítidla");
            Click(_screen,"LibraryStructure");
            await Until(()=>events.RowCount==pending && Find<Label>(_screen,"StructureScopeSummary").Text.Contains("Vybrané feedy 1",StringComparison.Ordinal),
                "filtered monitor entry from library");
            await Until(()=>Find<TextBox>(_screen,"StructureDetails").Text.Contains("Původní cesta",StringComparison.Ordinal),
                "monitor detail loaded on the marked critical row");
            await CapturePolish(app,"04-monitoring");

            Choose(Find<ComboBox>(_screen,"StructureImportanceFilter"),"Kritická");
            Choose(Find<ComboBox>(_screen,"StructureKindFilter"),"Odstraněný element");
            Find<TextBox>(_screen,"StructurePathFilter").Text="5:price";
            Click(_screen,"StructureApply");
            await Until(()=>events.RowCount==1 && HasRow(events,4,"/shop/row/price"),"kind, severity and canonical path are global filters");
            Select(events,4,"/shop/row/price");
            var revisionGrid=Grid(_screen,"StructureRevisions");
            await Until(()=>revisionGrid.RowCount>0 && Find<Button>(_screen,"StructureMapping").Enabled,"specific mapping evidence");
            Check(HasRow(revisionGrid,4,"Nákupní cena") &&
                Find<TextBox>(_screen,"StructureDetails").Text.Contains("Povinná vazba",StringComparison.Ordinal),"required purchase price impact");
            SelectTab(_screen,"StructureDetailTabs","Dopad na mapování");
            await CapturePolish(app,"05-dopad-na-mapovani");
            await DriveModal(_screen,"StructureMapping","MappingEditor",async editor=>
            {
                await Until(()=>Find<ComboBox>(editor,"MappingSnapshot").SelectedItem!=null &&
                    Find<Label>(editor,"MappingMonitorHint").Text.Contains("/shop/row/price",StringComparison.Ordinal),"mapping editor opened with historical context");
                var selected=Find<ComboBox>(editor,"MappingSnapshot").SelectedItem!;
                var acquisition=(FeedAcquisitionEntry)selected.GetType().GetProperty("Value")!.GetValue(selected)!;
                Check(acquisition.Id==updated.Acquisition,"editor selects exactly the observed acquisition");
                var targets=Grid(editor,"MappingTargets");
                await Until(()=>targets.CurrentRow?.Cells[1].Value?.ToString()=="Nákupní cena","editor focuses the affected binding");
                Click(editor,"MappingCloseEditor");
            });
            Click(_screen,"NavigateAnalysis");
            await Until(()=>events.RowCount==1 && Find<Button>(_screen,"StructureMark").Enabled,"critical event returned from mapping");
            Click(_screen,"StructureMark");
            await Until(()=>events.RowCount==0 && Find<Label>(_screen,"StructureStatus").Text.Contains("0 z 0",StringComparison.Ordinal),
                "mark removes event from pending filter");
            Choose(Find<ComboBox>(_screen,"StructureReviewFilter"),"Zkontrolované");
            await Until(()=>events.RowCount==1 && HasRow(events,6,"Zkontrolovaná"),"reviewed event available through history");
            await CapturePolish(app,"06-zkontrolovano");
            Click(_screen,"NavigateOverview");
            await Until(()=>Find<Label>(_screen,"OverviewStructureSummary").Text.Contains($"Nezkontrolované {pending-1:N0}",StringComparison.Ordinal),
                "overview refreshes reviewed totals");
            CountPending(pending-1);

            var host=Field<ModuleHost>(app,"_host");
            app.ShowHome();
            await _module.ShutdownAsync(CancellationToken.None);
            var modules=Field<Dictionary<string,IModule>>(host,"_modules");
            var initialized=Field<HashSet<string>>(host,"_initialized");
            var fresh=(IModule)Activator.CreateInstance(_module.GetType())!;
            _module.Dispose();
            initialized.Remove("XmlFeedExplorer");
            // RN-02.1: the host keeps open working contexts apart from initialized modules; a context still marked open
            // is not initialized again, so the emulated restart clears it like a closed tab does.
            Field<HashSet<string>>(host,"_open").Remove("XmlFeedExplorer");
            modules["XmlFeedExplorer"]=fresh;
            app.SetTheme(HubTheme.Dark);
            app.OpenModule("XmlFeedExplorer");
            _module=fresh;_screen=fresh.Screen;
            await Until(()=>(_scheduler=Field<UpdateScheduler>(_screen,"_scheduler"))!=null,"module restart uses original isolated catalog");
            Click(_screen,"NavigateOverview");
            await Until(()=>Find<Label>(_screen,"OverviewStructureSummary").Text.Contains($"Nezkontrolované {pending-1:N0}",StringComparison.Ordinal),
                "pending totals survive module restart");
            Check(_scheduler.Catalog.ReadStructureEvent(critical.Id)?.Event.ReviewedAt!=null,"review time persists in catalog");
            ActivateLink(Find<LinkLabel>(_screen,"OverviewStructureSummary"));
            var darkEvents=Grid(_screen,"StructureEvents");
            await Until(()=>darkEvents.RowCount==pending-1 && Find<Button>(_screen,"StructureApply").Enabled,"pending page after restart");
            SelectTab(_screen,"StructureDetailTabs","Výskyty");
            await Until(()=>Grid(_screen,"StructurePathHistory").RowCount>0,"stored observation dates in dark theme");
            await CapturePolish(app,"07-tmavy-motiv");
            Passed.Add("G3.1 verified Review and prior index, library and overview alerts, global filters, actual structural detail, mapping jump, review and catalog reopen");

            void CountPending(long expected)
            {
                string text=Find<Label>(_screen,"OverviewStructureSummary").Text;
                Check(text.Contains($"Nezkontrolované {expected:N0}",StringComparison.Ordinal),"overview unread totals");
            }
        }

        private static string MonitorXml(bool changed)
        {
            string longName=string.Concat(Enumerable.Repeat("Technické vlastnosti syntetické stolní lampy. ",54));
            return "<shop><row><id>00000000</id><name>"+longName+"</name>"+
                (changed?"<salePrice>119</salePrice><catalogNote>nová cesta</catalogNote>":"<price>100</price>")+
                "<height>-1</height></row><row><id>036000291452</id><name>Lampa Mira</name>"+
                (changed?"<salePrice>135</salePrice>":"<price>130</price>")+"<height>1</height></row></shop>";
        }
    }
}
