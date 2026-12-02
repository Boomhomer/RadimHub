using System.Reflection;
using RadimHub.Contracts;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private sealed partial class MappingJourney
    {
        private async Task VerifyH3(bool reopened)
        {
            await OpenShell(reopen:reopened);
            var catalog=_scheduler.Catalog;
            if(reopened)
            {
                var saved=catalog.ReadLibrary().Feeds.Single(f=>f.Name=="Ukázkový katalog H3");
                Check(saved.Policy.Definition.Mode==IndexMode.Semantic && saved.Policy.Definition.RevisionId!=null &&
                    catalog.ActiveGeneration(saved.Id)!=null,"detail, policy and generation persist");
                await _module.ShutdownAsync(CancellationToken.None);
                Passed.Add("Restart restores the saved feed and semantic policy.");
                return;
            }
            await File.WriteAllTextAsync(_fixture,"<feed>"+string.Concat(Enumerable.Range(1,12).Select(i=>
                $"<r><EAN>85910000{i:00000}</EAN><Nazev>Svítilna {i}</Nazev><Zar>2 roky</Zar><Obrazek>A.jpg</Obrazek><Obrazek>B.jpg</Obrazek>"+
                "<Kapacita>3000</Kapacita><Popis>Ukázková hodnota</Popis></r>"))+"</feed>");
            var scope=new FeedScope([_feed]);
            var structural=await _scheduler.Enqueue(scope,UpdateOperation.IfChanged).Single().Completion;
            Check(structural.State==UpdateState.Current,"structural generation");
            var snapshot=structural.Acquisition!.Value;
            var profile=await _scheduler.CreateMapping().ProfileSnapshotAsync(_feed,snapshot);
            var schema=catalog.PrepareSemanticSchema();
            var id=Bind("gtin","EAN");
            var warranty=Bind("warranty","Zar");
            warranty=warranty with { Normalization=new(schema.Fields.Single(f=>f.Id==warranty.FieldId).EffectiveTarget!,
                [new(UnitSourceKind.Inline)]) };
            const string prefix="https://cdn.example.org/";
            var plan=new MappingPlan(profile.Paths.Single(p=>p.Path.LocalName=="r").Path.Canonical,new(),
                [id,Bind("name","Nazev"),warranty,Bind("image","Obrazek") with {Transforms=[new(TransformKind.Prefix,prefix)]},
                Bind("gallery","Obrazek",Multiplicity.All) with {Transforms=[new(TransformKind.Prefix,prefix)]},
                Bind("parameters",".",Multiplicity.All) with {Parameters=[new(new(Guid.NewGuid(),"Kapacita","Kapacita",
                    Maximum:8,ValueLimit:4096,CountLimit:8))]}]);
            catalog.SaveEditorDraft(_feed,null,plan,[id.FieldId]);
            Click(_screen,"MappingRefresh");
            await Until(()=>HasRow(Grid(_screen,"MappingFeeds"),2,"Koncepty · 1"),"mapping draft listed");
            Select(Grid(_screen,"MappingFeeds"),0,"Ateliér Orion · svítidla");
            await DriveModal(_screen,"MappingOpenEditor","MappingEditor",async editor =>
            {
                await Ready(editor,true);
                var area=Screen.FromControl(editor).WorkingArea;
                editor.Bounds=new Rectangle(area.Location,new(Math.Min(area.Width,1366),Math.Min(area.Height,768)));
                var workspace=Find<Panel>(editor,"MappingWorkspace");
                var primary=Find<Button>(editor,"MappingConfirm");
                var tree=Find<TreeView>(editor,"MappingSourceTree");
                Check(tree.SelectedNode?.Tag is PathStatistics {Path.LocalName:"r"} && tree.SelectedNode.IsExpanded &&
                    tree.SelectedNode.Parent!.IsExpanded && tree.SelectedNode.Nodes.Cast<TreeNode>().Any(n=>n.ToolTipText.Contains("EAN / GTIN")),
                    "saved record path and marked children automatically revealed");
                workspace.AutoScrollPosition=Point.Empty;
                await Measure(editor,"normal-h3",verify:true);
                await Capture(editor,"01-mapping-normal");
                Check(workspace.VerticalScroll.Visible && primary.Text=="Ověřit mapování","scroll and verification are available");
                Click(editor,"MappingConfirm");
                var preview=Grid(editor,"MappingPreviewRows");
                await Until(()=>preview.RowCount>=18 && primary.Text=="Uložit a indexovat","verification shows complete preview");
                var viewport=workspace.RectangleToScreen(workspace.ClientRectangle);
                Check(workspace.AutoScrollPosition.Y<0 && Rectangle.Intersect(viewport,preview.RectangleToScreen(preview.ClientRectangle)).Height>=95 &&
                    HasRow(preview,3,"24 měsíce") && preview.Rows.Cast<DataGridViewRow>().Any(r=>r.Cells[3].Value?.ToString()?.Contains(prefix+"B.jpg")==true),
                    "automatic scrolling, converted warranty and transformed gallery");
                await Capture(editor,"02-preview-normal");
                var vertical=Find<SplitContainer>(editor,"MappingEditorResults");
                var horizontal=Find<SplitContainer>(editor,"MappingEditorSources");
                Click(editor,"MappingTogglePreview");
                Check(vertical.Panel2Collapsed,"preview collapses from its header");
                Click(editor,"MappingTogglePreview");
                Check(!vertical.Panel2Collapsed,"preview restores without changing the saved proof");
                Click(editor,"MappingToggleSource");
                Check(horizontal.Panel1Collapsed && Grid(editor,"MappingTargets").Visible,"source collapse leaves targets available");
                Click(editor,"MappingToggleSource");
                MoveSplitter(horizontal,44);
                MoveSplitter(vertical,61);
                editor.Size=new(1180,720);
                await Measure(editor,"resized-h3",verify:true);
                Check(SavedRatio(horizontal)==44 && SavedRatio(vertical)==61,"splitters remain adjustable through resizing");
                editor.Size=new(1366,768);
                var saveOnly=Find<Button>(editor,"MappingUseWithoutIndex");
                Check(saveOnly.Visible && saveOnly.Enabled && catalog.GetUpdatePolicy(_feed).Definition.Mode==IndexMode.Structural,
                    "verification alone leaves index policy");
                var usage=Find<Label>(editor,"MappingIndexUsage");
                var progress=Find<ProgressBar>(editor,"MappingIndexProgress");
                bool sawProgress=false;
                void Observe(object? sender,EventArgs e) { if(progress.Visible) sawProgress=true; }
                progress.VisibleChanged+=Observe;
                Click(editor,"MappingConfirm");
                await Until(()=>sawProgress && usage.Text.StartsWith("Indexuji revizi",StringComparison.Ordinal) ||
                    usage.Text.StartsWith("Indexace dokončena",StringComparison.Ordinal),"editor shows indexing progress");
                if(progress.Visible) await Capture(editor,"03-index-progress");
                await Until(()=>catalog.GetUpdatePolicy(_feed).Definition.Mode==IndexMode.Semantic &&
                    catalog.UpdateHistory(_feed).Any(a=>a.Operation==UpdateOperation.Reindex && a.State==UpdateState.Current),
                    "one-step save and index reindexes verified snapshot");
                await Until(()=>usage.Text.StartsWith("Indexace dokončena",StringComparison.Ordinal) && !progress.Visible,
                    "editor stays open and reports the result");
                progress.VisibleChanged-=Observe;
                Check(sawProgress && editor.Visible && primary.Text=="Ověřit mapování" && !primary.Enabled && !saveOnly.Visible,
                    "progress was visible and nothing is left to do");
                await Capture(editor,"03-index-result");
                var semantic=catalog.UpdateHistory(_feed).First(a=>a.Operation==UpdateOperation.Reindex);
                Check(semantic.Acquisition==snapshot && semantic.ResultGeneration!=structural.ResultGeneration,"same snapshot, new active generation");
                Click(editor,"MappingCloseEditor");
            });
            using(var search=catalog.OpenSearch(scope,new(Fields:[id.FieldId],Interpreted:true)))
            {
                var hit=search.Query("8591000000001").Next().Single();
                var record=new SearchRecord(hit.Identity,hit.Ordinal);
                Check(search.RecordValues(record).Rows.Any(v=>v.Field==warranty.FieldId && v.Interpreted && v.Text=="24"),
                    "EAN search and indexed warranty");
                var imageBuilder=_screen.GetType().Assembly.GetType("RadimHub.Modules.XmlFeedExplorer.ProductImageSnapshots")!;
                var images=imageBuilder.GetMethod("FromSearch",BindingFlags.Static|BindingFlags.NonPublic)!
                    .Invoke(null,[search,schema,catalog.ReadLibrary(),new[]{(record,false)},null,CancellationToken.None])!;
                var products=(Array)images.GetType().GetProperty("Products")!.GetValue(images)!;
                var product=products.GetValue(0)!;
                var requests=((IEnumerable<ImageDownloadRequest>)product.GetType()
                    .GetMethod("Requests",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(product,[false])!).ToArray();
                Check(requests.Select(r=>r.Url).SequenceEqual([prefix+"A.jpg",prefix+"B.jpg"]) &&
                    requests[0].Role==ImageRole.Main && requests[1].Role==ImageRole.Gallery && requests[1].GalleryOrdinal==1 &&
                    requests[0].Provenance?.Details?.GetValueOrDefault("duplicateBindings")=="1",
                    "search image snapshot uses transformed urls, preserves duplicate roles and starts gallery at one");
            }
            shell.SetTheme(HubTheme.Dark);
            await DriveModal(_screen,"MappingOpenEditor","MappingEditor",async editor=>
            {
                await Ready(editor,true);
                editor.WindowState=FormWindowState.Maximized;
                await Measure(editor,"maximized-h3-dark",verify:true);
                await Capture(editor,"04-mapping-maximized-dark");
                Click(editor,"MappingCloseEditor");
            });
            Click(_screen,"NavigateLibrary");
            await Until(()=>HasRow(Grid(_screen,"FeedLibraryGrid"),1,"Ateliér Orion · svítidla"),"feed visible in library");
            Select(Grid(_screen,"FeedLibraryGrid"),1,"Ateliér Orion · svítidla");
            await DriveModal(_screen,"OpenFeedDetail","FeedDetails",async detail=>
            {
                Find<TextBox>(detail,"FeedName").Text="Ukázkový katalog H3";
                SelectTab(detail,"FeedDetailTabs","Indexace");
                var mode=Find<ComboBox>(detail,"IndexMode");
                Check(mode.SelectedItem is IndexMode.Semantic && Find<ComboBox>(detail,"MappingRevision").Visible &&
                    !Find<TextBox>(detail,"SelectivePaths").Visible && !Find<TextBox>(detail,"RecordPath").Visible,
                    "semantic mode displays only relevant controls");
                Choose(mode,"Selective");
                Check(Find<TextBox>(detail,"SelectivePaths").Visible && !Find<ComboBox>(detail,"MappingRevision").Visible,
                    "selective mode exposes canonical paths");
                Choose(mode,"Semantic");
                await Capture(detail,"05-feed-detail-indexing-dark");
                Click(detail,"SaveFeedChanges");
                await Until(()=>catalog.Load(_feed).Definition.Name=="Ukázkový katalog H3" &&
                    Find<Button>(detail,"SaveFeedChanges").Enabled,"detail changes saved in place");
                Click(detail,"CloseFeedDetail");
            });
            var savedState=catalog.Load(_feed);
            var savedPolicy=catalog.GetUpdatePolicy(_feed);
            var activeId=catalog.ActiveGeneration(_feed);
            catalog.ConfigureFeed(savedState.Definition with {Sources=[savedState.Definition.Sources[0] with
                {Location=Path.Combine(_root,"missing-for-diagnostics.xml")}]},savedPolicy with {Retries=0},savedState.Revision);
            var failure=await _scheduler.Enqueue(scope,UpdateOperation.Check).Single().Completion;
            Check(failure.Diagnostic=="SourceMissing" && failure.FailurePhase==UpdateFailurePhase.Source &&
                catalog.ActiveGeneration(_feed)==activeId,"simulated failure keeps the active generation");
            catalog.ConfigureFeed(savedState.Definition,savedPolicy,catalog.Load(_feed).Revision);
            await Until(()=>HasRow(Grid(_screen,"FeedLibraryGrid"),1,"Ukázkový katalog H3"),"edited feed visible");
            Select(Grid(_screen,"FeedLibraryGrid"),1,"Ukázkový katalog H3");
            await DriveModal(_screen,"OpenFeedDetail","FeedDetails",async detail=>
            {
                SelectTab(detail,"FeedDetailTabs","Historie");
                SelectTab(detail,"FeedHistoryTabs","Aktualizace");
                SelectRow(Grid(detail,"AttemptHistory"),0);
                var button=Descendants(detail).OfType<Button>().Single(b=>b.Name=="OpenHistoryEntry" && b.Visible);
                await DriveModal(button.PerformClick,"UpdateAttemptDetails",async audit=>
                {
                    var displayed=Descendants(audit).OfType<Label>().Select(l=>l.Text).ToArray();
                    Check(displayed.Contains("SourceMissing") && displayed.Contains("Kontrola nebo načtení zdroje") &&
                        displayed.Contains(failure.Id.ToString()) && !displayed.Any(line=>line.Contains(_root,StringComparison.Ordinal)),
                        "attempt detail shows code, phase and identifier without local source path");
                    await Capture(audit,"06-update-diagnostics-dark");
                    Click(audit,"CloseDiagnostics");
                });
                Click(detail,"CloseFeedDetail");
            });
            await _module.ShutdownAsync(CancellationToken.None);
            File.WriteAllText(Path.Combine(output,"restart-directory.txt"),Path.GetFileName(_root));
            Passed.Add("Scrollable mapping, verification, explicit semantic handoff, EAN lookup and direct feed edit.");

            MappingField Bind(string key,string selector,Multiplicity multiplicity=Multiplicity.First)
            {
                var field=schema.Fields.Single(f=>f.Key==key);
                return new(field.Id,field.Name,selector,field.Category,Policy:multiplicity,Type:field.Type);
            }
        }
    }
}
