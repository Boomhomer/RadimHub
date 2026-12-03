using RadimHub.Contracts;
using RadimHub.Shell;

public static partial class StartupHook
{
    private sealed partial class MappingJourney
    {
        private async Task VerifyRemainingOmissions(MainForm app,string feed,Guid gtin,Guid before,Guid after)
        {
            const string ean="8591000000001";
            SelectTab(_screen,"AnalyticsWorkspaces","Duplicity");
            await DriveModal(_screen,"DuplicatesScope","DuplicatesScopeWindow",form=>
            {
                Find<CheckBox>(form,"DuplicatesAllFeeds").Checked=false;
                Mark(form,"DuplicatesFeedChoices",feed);
                SelectTab(form,"DuplicatesScopeTabs","Identita");
                Choose(Find<ComboBox>(form,"DuplicatesIdentity1"),"Název");
                Click(form,"DuplicatesSaveScope");
                return Task.CompletedTask;
            });
            SelectTab(_screen,"DuplicatesResults","Identita záznamů");
            Click(_screen,"DuplicatesRun");
            var duplicates=Grid(_screen,"DuplicatesFindings");
            await Until(()=>HasRow(duplicates,6,"Identifikátor vynechán při překročení limitu"),"duplicates show excluded identity");
            Select(duplicates,6,"Identifikátor vynechán při překročení limitu");
            await BothThemes("06-duplicity");

            SelectTab(_screen,"AnalyticsWorkspaces","Historie hodnot");
            SelectTab(_screen,"HistoryValueModes","Dvě generace");
            await DriveModal(_screen,"HistoryValueScope","HistoryScopeWindow",async form=>
            {
                Choose(Find<ComboBox>(form,"HistoryFeed"),feed);
                await Until(()=>Find<ComboBox>(form,"HistoryBefore").Items.Count>=2,"historical generations ready");
                PickGeneration("HistoryBefore",before);
                PickGeneration("HistoryAfter",after);
                SelectTab(form,"HistoryInventoryTabs","Sledovaná pole");
                KeepOnly(Find<CheckedListBox>(form,"HistoryPairFieldChoices"),"Název");
                Click(form,"HistoryAccept");

                void PickGeneration(string name,Guid id)
                {
                    var box=Find<ComboBox>(form,name);
                    box.SelectedIndex=Enumerable.Range(0,box.Items.Count).Single(i=>box.Items[i]!.ToString()!.Contains(id.ToString()[..8],StringComparison.Ordinal));
                }
            });
            Choose(Find<ComboBox>(_screen,"HistoryValueKind"),"Nejisté hodnoty");
            Click(_screen,"HistoryValueRun");
            var paired=Grid(_screen,"HistoryValueResults");
            await Until(()=>HasRow(paired,1,ean) && Available(_screen,"HistoryValueOpenMembers"),"historical pair ready");
            Select(paired,1,ean);
            Click(_screen,"HistoryValueOpenMembers");
            var changes=Grid(_screen,"HistoryValueChanges");
            await Until(()=>HasRow(changes,0,"Název") && OmissionVisible(changes),"paired values show omission");
            await BothThemes("07-parovani");

            SelectTab(_screen,"HistoryValueModes","Časová historie produktu");
            await DriveModal(_screen,"HistoryTimelineScope","HistoryTimelineWindow",form=>
            {
                KeepOnly(Find<CheckedListBox>(form,"HistoryTimelineFeeds"),feed);
                Find<TextBox>(form,"HistoryTimelineProduct1").Text=ean;
                SelectTab(form,"HistoryTimelineSettings","Sledovaná pole");
                KeepOnly(Find<CheckedListBox>(form,"HistoryTimelineFieldChoices"),"Název");
                Click(form,"HistoryTimelineAccept");
                return Task.CompletedTask;
            });
            Click(_screen,"HistoryTimelineRun");
            await Until(()=>OmissionVisible(Grid(_screen,"HistoryTimelineValues")),"timeline shows omission");
            await BothThemes("08-casova-historie");

            SelectTab(_screen,"AnalyticsWorkspaces","Obohacování dat");
            var fields=Grid(_screen,"EnrichmentFields");
            await Until(()=>fields.Rows.Count>20,"enrichment field choices loaded");
            Find<TextBox>(_screen,"EnrichmentInput").Text="EAN\tPoznámka\r\n"+ean+"\tsyntetický vstup";
            Click(_screen,"EnrichmentPreviewRun");
            await Until(()=>Grid(_screen,"EnrichmentPreview").RowCount==1,"synthetic enrichment input ready");
            SelectTab(_screen,"EnrichmentSteps","2 · Zdroje a klíč");
            Find<CheckBox>(_screen,"EnrichmentAllFeeds").Checked=false;
            KeepOnly(Find<CheckedListBox>(_screen,"EnrichmentFeeds"),feed);
            var keys=Grid(_screen,"EnrichmentKeys");
            keys.Rows[0].Cells[1].Value=0;
            keys.Rows[0].Cells[2].Value=gtin;
            SelectTab(_screen,"EnrichmentSteps","3 · Výstupní pole");
            foreach(DataGridViewRow row in fields.Rows)
                row.Cells[0].Value=Equals(row.Cells[1].Value,"Název");
            SelectTab(_screen,"EnrichmentSteps","4 · Strategie");
            Click(_screen,"EnrichmentRun");
            var result=Grid(_screen,"EnrichmentResults");
            await Until(()=>result.RowCount==1 && OmissionVisible(result),"enrichment result shows omission");
            int title=result.Columns.Cast<DataGridViewColumn>().Single(col=>col.HeaderText=="Název").Index;
            foreach(var (theme,label) in Themes())
            {
                app.SetTheme(theme);
                await Until(()=>result.RowCount==1 && Find<Button>(_screen,"EnrichmentRun").Enabled,"enrichment results ready");
                result.CurrentCell=result[title,0];
                await Until(()=>Available(_screen,"EnrichmentDetail"),"candidate detail available");
                await DriveModal(_screen,"EnrichmentDetail","EnrichmentCandidateWindow",async form=>
                {
                    var candidates=Grid(form,"EnrichmentCandidates");
                    await Until(()=>candidates.RowCount==1 && OmissionVisible(candidates),"omitted enrichment evidence displayed");
                    candidates.CurrentCell=candidates[2,0];
                    Check(!Find<Button>(form,"EnrichmentChooseCandidate").Enabled,"omitted candidate cannot be selected");
                    await Capture(form,"09-obohacovani-"+label);
                    Click(form,"EnrichmentDetailClose");
                });
            }
            Passed.Add("Omissions in duplicates, paired values, timeline and enrichment checked in both themes");

            async Task BothThemes(string name)
            {
                foreach(var (theme,label) in Themes())
                {
                    app.SetTheme(theme);
                    await Capture(app,name+"-"+label);
                }
            }

            static (HubTheme Theme,string Label)[] Themes()=>[(HubTheme.Light,"svetly"),(HubTheme.Dark,"tmavy")];

            static void KeepOnly(CheckedListBox choices,string label)
            {
                for(int i=0;i<choices.Items.Count;i++)
                    choices.SetItemChecked(i,choices.Items[i]!.ToString()!.StartsWith(label,StringComparison.Ordinal));
            }

            static bool OmissionVisible(DataGridView grid)=>grid.Rows.Cast<DataGridViewRow>().Any(row=>
                row.Cells.Cast<DataGridViewCell>().Any(cell=>cell.Value?.ToString()?.Contains("vynechán",StringComparison.OrdinalIgnoreCase)==true ||
                    cell.Value?.ToString()?.Contains("vynecháno",StringComparison.OrdinalIgnoreCase)==true));
        }
    }
}
