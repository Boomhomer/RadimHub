using RadimHub.Contracts;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginOverflow(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } app) return;
        Application.Idle -= BeginOverflow;
        Control.CheckForIllegalCrossThreadCalls = true;
        string? final = Environment.GetEnvironmentVariable("RADIMHUB_V6C_FINAL");
        string? consumers = final ?? Environment.GetEnvironmentVariable("RADIMHUB_V6C");
        var output = Path.GetFullPath(consumers ?? Environment.GetEnvironmentVariable("RADIMHUB_V6B")!);
        Directory.CreateDirectory(output);
        try
        {
            var journey = new MappingJourney(app, output);
            await journey.VerifyOverflow(app, consumers != null, final != null);
            File.WriteAllLines(Path.Combine(output, "result.txt"), [..journey.Passed, $"DPI: {app.DeviceDpi}"]);
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failed.txt"), error.ToString());
            Environment.ExitCode = 1;
        }
        finally { if (!app.IsDisposed) app.Close(); }
    }

    private sealed partial class MappingJourney
    {
        internal async Task VerifyOverflow(MainForm app, bool consumers, bool final)
        {
            await OpenShell();
            const string feedName = "Ateliér Orion · svítidla";
            const string prefix = "<feed><r><EAN>8591000000001</EAN><Nazev>Svítilna</Nazev><Popis>", suffix = "</Popis></r></feed>";
            await File.WriteAllTextAsync(_fixture, prefix + "Krátký" + suffix);
            var catalog = _scheduler.Catalog;
            Task<UpdateAttempt> Run(UpdateOperation operation) => _scheduler.Enqueue(new([_feed]), operation).Single().Completion;
            var initial = await Run(UpdateOperation.IfChanged);
            Check(initial.State == UpdateState.Current, "structural generation");
            Guid snapshot = initial.Acquisition!.Value;
            var mapper = _scheduler.CreateMapping();
            var profile = await mapper.ProfileSnapshotAsync(_feed, snapshot);
            var schema = catalog.PrepareSemanticSchema().Fields.ToDictionary(field => field.Key);
            MappingField Bind(string key, string selector) => new(schema[key].Id, schema[key].Name, selector, schema[key].Category,
                schema[key].Required, Policy: Multiplicity.First, Type: schema[key].Type);
            var id = Bind("gtin", "EAN");
            Guid[] keys = [id.FieldId];
            var record = profile.Paths.Single(path => path.Path.Kind == NodeKind.Element && path.Path.LocalName == "r").Path.Canonical;
            var displayName = Bind("name", "Nazev");
            if (consumers) displayName = displayName with { ValueLimit = 16 };
            var draft = catalog.SaveEditorDraft(_feed, null, new(record, new(), [id, displayName]), keys);
            Click(_screen, "MappingRefresh");
            await Until(() => HasRow(Grid(_screen, "MappingFeeds"), 2, "Koncepty · 1"), "mapping draft listed");
            Select(Grid(_screen, "MappingFeeds"), 0, feedName);
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, true);
                var targets = Grid(editor, "MappingTargets");
                Select(targets, 1, schema["gtin"].Name);
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", binding =>
                {
                    var policy = Find<ComboBox>(binding, "BindingOverflow");
                    Check(!policy.Enabled && policy.Text.Contains("dosavadní chování", StringComparison.Ordinal), "legacy key remains Stop and locked");
                    Click(binding, "MappingBindingClose");
                    return Task.CompletedTask;
                });
                Select(targets, 1, schema["description"].Name);
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    Find<TextBox>(binding, "BindingSelector").Text = "Popis";
                    Find<NumericUpDown>(binding, "BindingValueLimit").Value = 16;
                    var policy = Find<ComboBox>(binding, "BindingOverflow");
                    Check(policy.Enabled && policy.Text == "Vynechat hodnotu a nahlásit", "new optional binding recommends Omit");
                    await Capture(binding, "01-politika-nove-vazby");
                    var required = Find<CheckBox>(binding, "BindingRequired");
                    required.Checked = true;
                    Check(!policy.Enabled && policy.Text == "Zastavit indexaci", "required binding forces Stop");
                    await Capture(binding, "02-politika-povinne-vazby");
                    required.Checked = false;
                    Choose(policy, "Vynechat hodnotu a nahlásit");
                    Click(binding, "MappingBindingApply");
                });
                Select(targets, 1, schema["name"].Name);
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", binding =>
                {
                    Check(Find<ComboBox>(binding, "BindingOverflow").Text.Contains("dosavadní chování", StringComparison.Ordinal),
                        "legacy optional binding preserves Stop before applying recommendations");
                    Click(binding, "MappingBindingClose");
                    return Task.CompletedTask;
                });
                Click(editor, "MappingRecordMore");
                Click(editor, "MappingRecommendOverflow");
                Click(editor, "MappingSaveDraft");
                await Until(() => !Find<Button>(editor, "MappingSaveDraft").Enabled && !Find<Button>(editor, "MappingCancel").Enabled,
                    "overflow policy saved in the draft");
                Click(editor, "MappingCloseEditor");
            });
            var saved = catalog.LoadRevision(draft.RevisionId);
            Check(saved.Plan.Fields.Single(field => field.FieldId == schema["description"].Id) is { Overflow: OverflowPolicy.Omit, ValueLimit: 16 } &&
                  saved.Plan.Fields.Single(field => field.FieldId == schema["name"].Id).Overflow == OverflowPolicy.Omit &&
                  saved.Plan.Fields.Single(field => field.FieldId == id.FieldId).Overflow == null, "draft carries explicit Omit and legacy Stop");
            Passed.Add("New binding recommends Omit, required and key bindings force Stop, and explicit recommendations update only optional legacy bindings");

            var preview = await mapper.PreviewEditorAsync(_feed, snapshot, profile.Id, saved.Plan, keys, [1]);
            var omit = catalog.ConfirmEditorDraft(saved.RevisionId, snapshot, profile.Id, preview.Proof);
            catalog.ConfigureSemanticIndex(omit.RevisionId);
            Guid? baseline = final ? (await Run(UpdateOperation.Reindex)).ResultGeneration : null;
            string updatedPrefix = consumers ? prefix.Replace("Svítilna", "Svítilna s vynechaným názvem", StringComparison.Ordinal) : prefix;
            await File.WriteAllTextAsync(_fixture, updatedPrefix + new string('x', 30) + suffix);
            var result = await Run(UpdateOperation.IfChanged);
            if (consumers)
            {
                Check(result.State == UpdateState.Current && result.Overflow is {Length:2}, "generation has omitted product name and description");
                await VerifyOmissionSearch(app);
                if (final)
                    await VerifyRemainingOmissions(app,feedName,id.FieldId,baseline!.Value,result.ResultGeneration!.Value);
                return;
            }
            Check(result.State == UpdateState.Current && result.Overflow?.Single().Maximum == 30, "index activated with one omission");
            await ShowOverflow("Zobrazit upozornění", "vynecháno 1", "Dokončeno s upozorněním", "03-aktualizace-upozorneni");
            Passed.Add("Overview and Updates both show the omission alongside the completed generation");

            var stopPlan = saved.Plan with
            {
                Fields = saved.Plan.Fields.Select(field => field.Overflow == OverflowPolicy.Omit ? field with { Overflow = OverflowPolicy.Stop } : field).ToArray()
            };
            var next = catalog.SaveEditorDraft(_feed, omit.RevisionId, stopPlan, keys);
            var stopPreview = await mapper.PreviewEditorAsync(_feed, snapshot, profile.Id, stopPlan, keys, [1]);
            catalog.ConfigureSemanticIndex(catalog.ConfirmEditorDraft(next.RevisionId, snapshot, profile.Id, stopPreview.Proof).RevisionId);
            var failed = await Run(UpdateOperation.Reindex);
            Check(failed.State == UpdateState.Failed && failed.ResultGeneration == result.ResultGeneration, "failed Stop preserves the active generation");
            app.SetTheme(HubTheme.Dark);
            await ShowOverflow("Zobrazit chybu", "nejméně 30", "Selhalo", "04-aktualizace-zastaveno-tmavy");
            Passed.Add("Overview and Updates show the field, selector, UTF-16 limit and first overflow after Stop");

            async Task ShowOverflow(string action, string reason, string status, string screenshot)
            {
                Click(_screen, "NavigateOverview");
                int row = -1;
                await Until(() => (row = Array.IndexOf(AttentionNames(), feedName)) >= 0 &&
                    AttentionAction(row) == action && AttentionReason(row).Contains(reason, StringComparison.Ordinal), "overflow in overview");
                Check(AttentionReason(row).Contains("Popis · limit 16 (UTF-16)", StringComparison.Ordinal), "overview shows selector and limit");
                if (action == "Zobrazit upozornění")
                {
                    Check(Find<LinkLabel>(_screen, "OverviewIssue0").Text == status, "recent result is completed with warnings");
                    await Capture(app, "05-prehled-upozorneni");
                }
                await DriveModal(_screen, $"OverviewAttentionAction{row}", "FeedDetails", async dialog =>
                {
                    var updates = Find<TabControl>(dialog, "FeedDetailTabs").SelectedTab!;
                    Check(updates.Text == "Aktualizace", "overflow opens Updates tab");
                    var labels = updates.Controls[0].Controls.OfType<Label>().ToArray();
                    var message = labels.SingleOrDefault(label => label.Text.Contains(reason, StringComparison.Ordinal));
                    Check(labels.Any(label => label.Text == status) && message != null &&
                          updates.RectangleToScreen(updates.ClientRectangle).Contains(message.RectangleToScreen(message.ClientRectangle)),
                        "Updates tab shows outcome and field diagnostic");
                    await Capture(dialog, screenshot);
                    Click(dialog, "CloseFeedDetail");
                });
            }
        }

        private async Task VerifyOmissionSearch(MainForm app)
        {
            Click(_screen, "NavigateSearch");
            var choices = Find<ComboBox>(_screen, "SearchTarget");
            await Until(() => choices.Items.Cast<object>().Any(item => item.ToString()=="EAN / GTIN"), "search has an indexed GTIN");
            Choose(choices, "EAN / GTIN");
            Find<TextBox>(_screen, "SearchText").Text="8591000000001";
            Click(_screen, "SearchRun");
            var results = Grid(_screen,"SearchResults");
            await Until(() => results.RowCount==1 && ShowsOmission(results), "search result shows the omitted name");
            await Capture(app, "01-vysledek");
            await DriveModal(_screen,"SearchWindow","SearchRecordWindow",async dialog =>
            {
                var values=Grid(dialog,"SearchDetailValues");
                await Until(()=>ShowsOmission(values),"record detail shows omitted values");
                await Capture(dialog,"02-detail");
                SelectTab(dialog,"SearchRecordTabs","Historie");
                var history=Grid(dialog,"SearchHistoryValues");
                await Until(()=>ShowsOmission(history),"product history shows the omitted name");
                await Capture(dialog,"03-historie");
                Click(dialog,"SearchCloseWindow");
            });
            Passed.Add("Search, product detail and product history show indexed omission evidence");

            app.SetTheme(HubTheme.Dark);
            Click(_screen,"NavigateAnalysis");
            await DriveModal(_screen,"AnalysisConfigure","AnalysisSettings",dialog=>
            {
                Mark(dialog,"AnalysisFieldChoices","Název");
                Click(dialog,"AnalysisUseSettings");
                return Task.CompletedTask;
            });
            Click(_screen,"AnalysisRun");
            var compared=Grid(_screen,"AnalysisResults");
            await Until(()=>HasRow(compared,0,"8591000000001") && Find<Button>(_screen,"AnalysisRun").Enabled,"comparison published");
            Select(compared,0,"8591000000001");
            Click(_screen,"AnalysisOpen");
            SelectTab(_screen,"AnalysisDetailTabs","Hodnoty");
            await Until(()=>ShowsOmission(Grid(_screen,"AnalysisValues")),"comparison displays the omitted value");
            await Capture(app,"04-porovnani-tmavy");

            SelectTab(_screen,"AnalyticsWorkspaces","Kvalita dat");
            Click(_screen,"QualityRun");
            var findings=Grid(_screen,"QualityFindings");
            await Until(()=>HasRow(findings,6,"Hodnota vynechána při překročení limitu"),"quality displays an unavailable value");
            Select(findings,6,"Hodnota vynechána při překročení limitu");
            await Capture(app,"05-kvalita-tmavy");
            Passed.Add("Comparison and quality distinguish omitted values in the dark theme");

            static bool ShowsOmission(DataGridView grid) => grid.Rows.Cast<DataGridViewRow>().Any(row=>
                row.Cells.Cast<DataGridViewCell>().Any(cell=>cell.Value?.ToString()?.Contains("⟨vynecháno",StringComparison.Ordinal)==true));
        }
    }
}
