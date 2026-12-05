using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;

public static partial class StartupHook
{
    private static async void BeginPolish(object? sender, EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell) return;
        Application.Idle-=BeginPolish;
        Control.CheckForIllegalCrossThreadCalls=true;
        string output=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_F6_EVIDENCE")!);
        bool restart=Environment.GetEnvironmentVariable("RADIMHUB_F6_RESTART")=="1";
        Directory.CreateDirectory(output);
        string stage=restart?"restart":"workspaces";
        var diagnostics=new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Report(object? _,System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs args)
        {
            if(diagnostics.Count>=20 || args.Exception.StackTrace is not string trace) return;
            if(trace.Contains(".ExplorerWorkspace..ctor",StringComparison.Ordinal) ||
               trace.Contains(".ApplyPosition",StringComparison.Ordinal))
                diagnostics.Enqueue(args.Exception.ToString());
        }
        AppDomain.CurrentDomain.FirstChanceException+=Report;
        try
        {
            var journey=new MappingJourney(shell,output);
            if(restart) await journey.VerifyPolishRestart(shell);
            else await journey.VerifyPolish(shell);
            File.WriteAllText(Path.Combine(output,stage+".json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Tests=journey.Passed, Images=journey.DpiImages, Dpi=shell.DeviceDpi, MonitorDpi=journey.MonitorDpi
            },new JsonSerializerOptions {WriteIndented=true}));
        }
        catch(Exception error)
        {
            File.WriteAllText(Path.Combine(output,stage+"-failed.txt"),error+Environment.NewLine+string.Join(Environment.NewLine,diagnostics));
            Environment.ExitCode=1;
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException-=Report;
            if(!shell.IsDisposed) shell.Close();
        }
    }

    private sealed partial class MappingJourney
    {
        public Dictionary<string,int> DpiImages {get;} = new();
        public List<int> MonitorDpi {get;} = [];

        public async Task VerifyPolish(MainForm app)
        {
            await OpenShell();
            await BuildSearchFixture(hardening:true,polish:true);
            File.WriteAllText(Path.Combine(output,"session.txt"),_root);
            app.ClientSize=new Size(1500,875);
            app.Location=new Point(10,10);
            await SeedHistory();
            await CheckSharedHeader(app);
            await CheckSectionsAndHistory(app);
            await CheckViewer(app);
            await CheckMapping(app);
            await CheckSearchPolish(app);
        }

        private async Task SeedHistory()
        {
            var catalog=_scheduler.Catalog;
            var insert=typeof(FeedCatalog).GetMethod("StoreAttempt",HiddenInstance)!;
            DateTimeOffset day=new(2026,1,18,9,0,0,TimeSpan.Zero);
            await Task.Run(()=>
            {
                for(int i=0;i<87;i++)
                {
                    DateTimeOffset started=day.AddMinutes(i/2); // Include ties at page boundaries.
                    var report=new UpdateAttempt(new Guid(i+1,0,0,new byte[8]),_feed,UpdateOperation.Check,started,1,null)
                    {
                        Ended=started.AddSeconds(1),
                        State=i%4==0?UpdateState.Failed:UpdateState.Unchanged,
                        Diagnostic=i%4==0?"Interrupted":null
                    };
                    insert.Invoke(catalog,[report]);
                }
                var first=catalog.AcquisitionHistory(_feed,1).Single();
                var second=catalog.AcquisitionHistory(_feed,first.Sequence,1).Single();
                Check(first.Sequence>second.Sequence && first.Id!=second.Id,"acquisition cursor");
            });
        }

        private async Task CheckSharedHeader(MainForm app)
        {
            foreach(string module in new[]{"Rozcestnik","ImageConverter","XmlFeedExplorer"})
            {
                app.OpenModule(module);
                await Until(()=>Descendants(app).Any(c=>c is ModuleBrandHeader && c.Visible), "module header "+module);
                var brand=Descendants(app).OfType<ModuleBrandHeader>().Single(c=>c.Visible);
                CheckBrand(brand);
            }
            Passed.Add("Shared brand header compatibility in Rozcestník and Image Converter");

            var header=Find<ModuleBrandHeader>(_screen,"ModuleBrandHeader");
            var sidebar=header.Parent!;
            int dpi=app.DeviceDpi;
            Check(Math.Abs(sidebar.Width-app.LogicalToDeviceUnits(ModuleLayoutTokens.SidebarWidth))<=3,"shared sidebar width");
            using var viewport=new Form {ClientSize=new(520,480),Location=app.Location,ShowInTaskbar=false,
                AutoScaleMode=AutoScaleMode.None};
            var sample=new ModuleBrandHeader("XmlFeedExplorer","XML Feed Explorer",null,wrapTitle:true);
            var stage=new ModuleSidebar(sample,new ModuleSidebarStack()) {Dock=DockStyle.None,Size=new(200,212)};
            viewport.Controls.Add(stage);
            viewport.Show(app);
            var title=Find<Label>(sample,"ModuleBrandTitle");
            var original=title.Font;
            float previous=1;
            foreach(float ratio in new[]{1f,1.25f,1.5f,2f})
            {
                stage.Scale(new SizeF(ratio/previous,ratio/previous));
                previous=ratio;
                using var font=new Font(original.FontFamily,original.Size*ratio,original.Style);
                try
                {
                    title.Font=font;
                    sample.PerformLayout();
                    CheckBrand(sample);
                }
                finally { title.Font=original; }
            }
            viewport.Close();
            Check(app.DeviceDpi==dpi,"layout simulation does not claim a different DPI");
            Passed.Add("Shared sidebar at real DPI and isolated brand-layout simulations at 100, 125, 150 and 200 percent");
        }

        private static void CheckBrand(ModuleBrandHeader brand)
        {
            var title=Find<Label>(brand,"ModuleBrandTitle");
            var art=Find<Control>(brand,"ModuleBrandArtwork");
            Check(title.Width>0 && title.Height>0 && art.Bottom<=title.Top && brand.ClientRectangle.Contains(title.Bounds) &&
                title.GetPreferredSize(new Size(title.Width,0)).Height<=title.Height,
                $"readable module title and artwork ({title.Width}x{title.Height}, preferred {title.GetPreferredSize(new Size(title.Width,0))})");
        }

        private async Task CheckSectionsAndHistory(MainForm app)
        {
            foreach(var theme in new[]{HubTheme.Light,HubTheme.Dark})
            {
                app.SetTheme(theme);
                foreach(string section in new[]{"Overview","Library","Viewer","Mapping","Search","Analysis","Tasks"})
                {
                    Click(_screen,"Navigate"+section);
                    Check(Find<ModuleNavigationItem>(_screen,"Navigate"+section).IsSelected,"active navigation "+section);
                }
                Check(Descendants(_screen).OfType<DataGridView>().Where(g=>g.Visible)
                    .All(g=>g.BackgroundColor==ControlTokens.For(theme==HubTheme.Dark).Panel),"task grid theme");
            }
            app.SetTheme(HubTheme.Light);
            Click(_screen,"NavigateLibrary");
            var library=Grid(_screen,"FeedLibraryGrid");
            await Until(()=>library.RowCount==3,"library shows feeds");
            SelectOrion(library);
            var source=library.Columns["source"]!;
            var menu=source.HeaderCell.ContextMenuStrip!;
            menu.Show(library,new Point(20,15));
            menu.Items.OfType<ToolStripMenuItem>().Single(i=>i.Text==source.HeaderText).PerformClick();
            menu.Close();
            Check(!source.Visible && library.Columns[0].Visible,"optional column uses actual header menu");
            library.Columns["feed-name"]!.Width=app.LogicalToDeviceUnits(215);
            var groups=Find<ComboBox>(_screen,"FilterGroup");
            groups.SelectedIndex=groups.Items.Cast<object>().ToList().FindIndex(i=>i.ToString()!.Contains("Ukázkové zdroje"));
            await Until(()=>library.RowCount==2,"library group filter");
            SelectOrion(library);
            await CapturePolish(app,"01-knihovna");
            await CheckWorkingFeed(app);
            Click(_screen,"NavigateLibrary");
            await DriveModal(_screen,"OpenFeedDetail","FeedDetails",async dialog=>
            {
                SelectTab(dialog,"FeedDetailTabs","Historie");
                var list=Grid(dialog,"AttemptHistory");
                Check(list.RowCount==25,"first bounded page");
                for(int i=2;i<=4;i++)
                {
                    Click(dialog,"AttemptHistoryNext");
                    int page=i;
                    await Until(()=>Find<Label>(dialog,"AttemptHistoryPage").Text.StartsWith($"Strana {page}"),"attempt page "+page);
                }
                Check(list.RowCount==12 && !Find<Button>(dialog,"AttemptHistoryNext").Enabled,"history beyond old 80-row window");
                await CapturePolish(dialog,"02-historie-starsi-strana");
                Click(dialog,"AttemptHistoryPrevious");
                await Until(()=>Find<Label>(dialog,"AttemptHistoryPage").Text.StartsWith("Strana 3") && list.RowCount==25,"history backward");
                Click(dialog,"CloseFeedDetail");
            });
            Passed.Add("Both palettes and navigation in seven sections, column visibility, group filter and four keyset history pages");
        }

        private async Task CheckViewer(MainForm app)
        {
            Click(_screen,"NavigateViewer");
            var viewer=Field<Control>(_screen,"_viewer");
            viewer.GetType().GetMethod("OpenFile",HiddenInstance)!.Invoke(viewer,[_fixture]);
            var table=Grid(viewer,"ViewerTable");
            await Until(()=>table.RowCount==25,"Viewer default page");
            var limit=Find<ComboBox>(viewer,"ViewerPageSize");
            limit.SelectedItem=10;
            await Until(()=>table.RowCount==10,"Viewer page size 10");
            Click(viewer,"ViewerNext");
            await Until(()=>Equals(table[0,0].Value,11L),"Viewer page step 10");
            app.SetTheme(HubTheme.Dark);
            var tree=Find<TreeView>(viewer,"ViewerStructure");
            tree.SelectedNode=tree.Nodes.Cast<TreeNode>().First(n=>n.Nodes.Count>0);
            tree.Focus();
            Check(tree.DrawMode==TreeViewDrawMode.OwnerDrawText,"tree selection native label replaced");
            await CapturePolish(app,"03-prohlizec-xml");
            SelectTab(viewer,"ViewerTabs","Statistiky");
            var stats=Grid(viewer,"ViewerStatistics");
            Check(HasRow(stats,1,"Maximální hloubka") && HasRow(stats,0,"Časté cesty"),"structure statistics table");
            await CapturePolish(app,"04-statistiky");
            Click(viewer,"ViewerToggleTree");
            Check(Find<SplitContainer>(viewer,"ViewerSplit").Panel1Collapsed,"Viewer hides tree");
            Passed.Add("Viewer page size, navigation, statistics and dark tree and toggle");
        }

        private async Task CheckMapping(MainForm app)
        {
            Click(_screen,"NavigateMapping");
            var grid=Grid(_screen,"MappingFeeds");
            await Until(()=>grid.RowCount==3,"mapping metadata");
            SelectOrion(grid,0);
            await DriveModal(_screen,"MappingOpenEditor","MappingEditor",async form=>
            {
                await Until(()=>Find<ComboBox>(form,"MappingSnapshot").Items.Count>0 &&
                    Grid(form,"MappingTargets").RowCount>0,"mapping editor ready");
                await Until(()=>Find<Button>(form,"MappingRunPreview").Enabled,"mapping preview action");
                Click(form,"MappingRunPreview");
                await Until(()=>Grid(form,"MappingPreviewRows").RowCount>0,"preview values and diagnostics");
                Check(Find<TreeView>(form,"MappingSourceTree").DrawMode==TreeViewDrawMode.OwnerDrawText,"dark editor tree");
                await CapturePolish(form,"05-mapping-editor");
                Click(form,"MappingToggleSource");
                Check(Find<SplitContainer>(form,"MappingEditorSources").Panel1Collapsed,"mapping source toggle");
                Click(form,"MappingToggleSource");
                Click(form,"MappingTogglePreview");
                Check(Find<SplitContainer>(form,"MappingEditorResults").Panel2Collapsed,"mapping results toggle");
                Click(form,"MappingTogglePreview");
                form.Close();
            });
            Passed.Add("Mapping editor workspace, target table and independent panel toggles");
        }

        private async Task CheckSearchPolish(MainForm app)
        {
            app.SetTheme(HubTheme.Light);
            Click(_screen,"NavigateSearch");
            var search=Field<Control>(_screen,"_search");
            var target=Find<ComboBox>(search,"SearchTarget");
            var text=Find<TextBox>(search,"SearchText");
            var grid=Grid(search,"SearchResults");
            using var block=new RenewalBlock();
            SetField(search,"_pinInterval",TimeSpan.FromMilliseconds(220));
            SetField<Func<IndexSearch,TimeSpan,CancellationToken,bool>>(search,"_renewPins",block.Renew);
            await Until(()=>target.Items.Cast<object>().Any(i=>i.ToString()=="EAN / GTIN"),"search metadata");
            await DriveModal(search,"SearchScope","SearchScopeDialog",form=>
            {
                Check(Find<CheckedListBox>(form,"SearchScopeFeeds").Items.Count==3 &&
                    Find<Button>(form,"SearchCloseScope").Visible,"search scope control layout");
                Click(form,"SearchCloseScope");
                return Task.CompletedTask;
            });
            Choose(target,"EAN / GTIN");
            text.Text="000042";
            Click(search,"SearchRun");
            await Until(()=>grid.RowCount==40 && Find<Button>(search,"SearchWindow").Enabled,"global results");
            int price=grid.Columns["sale_price"]!.Index,name=grid.Columns["name"]!.Index,id=grid.Columns["gtin"]!.Index;
            var nameColumn=grid.Columns[name];
            grid.Columns[price].DisplayIndex=2;
            nameColumn.Width=app.LogicalToDeviceUnits(206);
            Invoke(grid,"OnColumnHeaderMouseClick",new DataGridViewCellMouseEventArgs(name,-1,0,0,
                new MouseEventArgs(MouseButtons.Left,1,0,0,0)));
            Check(grid[name,0].Value?.ToString()=="Jantarová lampa 01","expected visual order");
            grid.SelectionMode=DataGridViewSelectionMode.CellSelect;
            grid.CurrentCell=grid[id,0];
            grid.ClearSelection();
            grid[id,0].Selected=true;
            grid[name,2].Selected=true;
            Invoke(grid,"OnKeyDown",new KeyEventArgs(Keys.Control|Keys.C));
            var copied=SpreadsheetRows(ReadClipboard().Xml);
            Check(copied.Length==3 && copied[1].All(c=>c.Value=="") && copied[2][^1].Value=="Jantarová lampa 03","geometry follows visual columns");
            await CapturePolish(app,"06-globalni-vysledky");
            grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
            SelectRow(grid,0);
            await DriveModal(search,"SearchWindow","SearchRecordWindow",async form=>
            {
                var detail=Grid(form,"SearchDetailValues");
                await Until(()=>detail.RowCount>0,"semantic detail");
                var rows=detail.Rows.Cast<DataGridViewRow>().Select(r=>r.Cells.Cast<DataGridViewCell>()
                    .Select(c=>c.Value?.ToString()??"").ToArray()).ToArray();
                Check(rows.Any(r=>r[2]=="000042" && r[3]=="000042"),"paired one-to-one field");
                var gallery=rows.Where(r=>r[2].Contains("/a.png") || r[2].Contains("/b.png") || r[3].Contains("/a.png")).ToArray();
                Check(gallery.Count(r=>r[2].Length>0 && r[3].Length==0)==2 &&
                    gallery.Count(r=>r[3].Contains("/a.png") && r[2].Length==0)==1,"multipart raw and single interpreted set");
                await CapturePolish(form,"07-semanticke-hodnoty");
                Click(form,"SearchCloseWindow");
            });
            var bulk=Find<CheckBox>(search,"SearchBulk");
            bulk.Checked=true;
            text.Text=string.Join("\r\n",Enumerable.Range(0,602).Select(i=>i<2?"000042":"000099"));
            Click(search,"SearchRun");
            var inputs=Grid(search,"SearchBulkRows");
            await Until(()=>inputs.RowCount==602 && !text.Visible,"bulk results and collapsed input");
            Check(Equals(inputs[1,0].Value,"000042") && Equals(inputs[1,1].Value,"000042") &&
                Equals(inputs[1,601].Value,"000099") && inputs.VirtualMode,"bulk input preserves order, duplicate and leading zeros");
            SelectRow(inputs,0);
            await Until(()=>grid.RowCount==40,"bulk drill-down");
            var session=Field<IndexSearch>(Field<object>(search,"_run"),"<Session>k__BackingField");
            var pinned=session.Generations.ToArray();
            await CapturePolish(app,"08-hromadne-hledani");
            Click(search,"SearchMaximizeResults");
            Check(Find<SplitContainer>(search,"SearchBulkSplit").Panel1Collapsed && Find<SplitContainer>(search,"SearchSplit").Panel2Collapsed,
                "bulk maximize matches");
            Click(search,"SearchMaximizeResults");
            Click(search,"SearchToggleInput");
            Check(text.Visible && text.Lines.Length==602 && session.Generations.SequenceEqual(pinned),"restored input and pinned session");
            Click(search,"SearchToggleInput");
            app.ClientSize=new Size(900,650);
            await Task.Delay(150);
            await CapturePolish(app,"09-kompaktni-okno");
            Check(grid.Width>150 && inputs.Height>28 && Find<Button>(search,"SearchMaximizeResults").Visible,
                $"compact bulk workspace ({grid.Size}, input {inputs.Size})");
            app.ClientSize=new Size(1500,875);
            await InspectMonitors(app,search);
            var split=Find<SplitContainer>(search,"SearchBulkSplit");
            int distance=(split.ClientSize.Height-split.SplitterWidth)*56/100;
            SetField(split,"_dragging",true);
            split.SplitterDistance=distance;
            Click(search,"SearchToggleDetail");
            Check(Find<SplitContainer>(search,"SearchSplit").Panel2Collapsed,"hide search detail");
            await Until(()=>Field<Task>(search,"_work").IsCompleted,"settled bulk page");
            await TestLayoutDocuments(search.GetType().Assembly);
            // Shell shutdown joins an in-flight renewal while the populated bulk session owns the generation pins.
            block.Arm();
            Task shutdown=Task.CompletedTask;
            try
            {
                await Until(()=>block.Entered,"renewal entered before module shutdown");
                shutdown=_module.ShutdownAsync(CancellationToken.None);
                await Until(()=>block.Canceled,"shutdown cancels pin renewal");
                Check(!session.LeaseExpired,"pin stays live while shutdown joins renewal");
            }
            finally { block.Resume(); }
            await shutdown;
            Check(session.LeaseExpired,"shutdown released result session");
            Passed.Add("Global and compact bulk workspace, side-by-side and unpaired mapped values, safe geometry and pinned shutdown");
        }

        public async Task VerifyPolishRestart(MainForm app)
        {
            app.WindowState=FormWindowState.Normal;
            app.Location=new Point(10,10);
            app.ClientSize=new Size(1500,875);
            var paths=new HubPaths(File.ReadAllText(Path.Combine(output,"session.txt")).Trim());
            SetField(Field<ModuleHost>(app,"_host"),"_paths",paths);
            var store=new ShellSettingsStore(paths.ShellDirectory);
            store.Load();
            SetField(app,"_settingsStore",store);
            app.OpenModule("XmlFeedExplorer");
            _screen=Field<Dictionary<string,IModule>>(Field<ModuleHost>(app,"_host"),"_modules")["XmlFeedExplorer"].Screen;
            await Until(()=>Find<ModuleNavigationItem>(_screen,"NavigateSearch").IsSelected,"restored section from previous process");
            var search=Field<Control>(_screen,"_search");
            var viewer=Field<Control>(_screen,"_viewer");
            var result=Grid(search,"SearchResults");
            var library=Grid(_screen,"FeedLibraryGrid");
            Check(result.Columns["name"]!.Width==app.LogicalToDeviceUnits(206) && result.Columns["sale_price"]!.DisplayIndex==2 &&
                !library.Columns["source"]!.Visible && Find<SplitContainer>(search,"SearchSplit").Panel2Collapsed &&
                Find<SplitContainer>(viewer,"ViewerSplit").Panel1Collapsed &&
                Equals(Find<ComboBox>(viewer,"ViewerPageSize").SelectedItem,10) && Find<TextBox>(search,"SearchText").Text=="",
                "restart restores widths, order, visibility, panels and page size without query");
            var bulkRatio=Find<SplitContainer>(search,"SearchBulkSplit").GetType().GetProperty("Preference")!
                .GetValue(Find<SplitContainer>(search,"SearchBulkSplit"))!;
            Check((int)bulkRatio.GetType().GetProperty("FirstPercent")!.GetValue(bulkRatio)! == 56,"restored dragged splitter ratio");
            Click(_screen,"NavigateLibrary");
            await Until(()=>library.SelectedRows.Count==1 &&
                library.SelectedRows[0].Cells["feed-name"].Value?.ToString()?.StartsWith("Ateliér Orion")==true,
                "library selection restored");
            Click(_screen,"ResetExplorerLayout");
            await Until(()=>result.Columns["name"]!.Width==app.LogicalToDeviceUnits(157),"column reset");
            Click(_screen,"NavigateSearch");
            await Until(()=>!Find<SplitContainer>(search,"SearchSplit").Panel2Collapsed,
                $"default detail on restored search viewport ({search.Size})");
            Check(library.Columns["source"]!.Visible && !Find<SplitContainer>(search,"SearchSplit").Panel2Collapsed &&
                !Find<SplitContainer>(viewer,"ViewerSplit").Panel1Collapsed &&
                Equals(Find<ComboBox>(viewer,"ViewerPageSize").SelectedItem,25),
                $"reset workspace defaults ({library.Columns["source"]!.Visible}, {Find<SplitContainer>(search,"SearchSplit").Panel2Collapsed}, " +
                $"{Find<SplitContainer>(viewer,"ViewerSplit").Panel1Collapsed}, {Find<ComboBox>(viewer,"ViewerPageSize").SelectedItem})");
            Passed.Add("Second Shell process restores saved settings and resets the workspace");
        }

        private async Task InspectMonitors(MainForm app,Control search)
        {
            var original=Screen.FromControl(app);
            var bounds=app.Bounds;
            int initial=app.DeviceDpi;
            MonitorDpi.Add(initial);
            foreach(var monitor in Screen.AllScreens.Where(m=>m.DeviceName!=original.DeviceName))
            {
                var area=monitor.WorkingArea;
                app.Bounds=new Rectangle(area.X+5,area.Y+5,Math.Min(area.Width-10,bounds.Width),Math.Min(area.Height-10,bounds.Height));
                await Until(()=>Screen.FromControl(app).DeviceName==monitor.DeviceName,"move Shell to another monitor");
                await Task.Delay(300);
                int dpi=app.DeviceDpi;
                MonitorDpi.Add(dpi);
                CheckBrand(Find<ModuleBrandHeader>(_screen,"ModuleBrandHeader"));
                Check(Grid(search,"SearchResults").Width>100,"usable result viewport on second monitor");
                if(dpi>initial && !DpiImages.ContainsKey("10-vyhledavani-vyssi-dpi.png"))
                    await CapturePolish(app,"10-vyhledavani-vyssi-dpi");
            }
            app.Bounds=bounds;
            await Until(()=>Screen.FromControl(app).DeviceName==original.DeviceName && app.DeviceDpi==initial,"return to first monitor");
            Passed.Add("Live Shell moved between available monitors; DPI read after the window moved");
        }

        private async Task TestLayoutDocuments(Assembly module)
        {
            await Task.Run(()=>
            {
                string path=Path.Combine(_root,"settings-probe");
                Directory.CreateDirectory(path);
                string filename=Path.Combine(path,"workspace.json");
                var type=module.GetType("RadimHub.Modules.XmlFeedExplorer.ExplorerSettings")!;
                var section=module.GetType("RadimHub.Modules.XmlFeedExplorer.ExplorerSection")!;
                const string old="""{"schemaVersion":1,"section":"Viewer","group":"ungrouped"}""";
                const string invalid="""{"schemaVersion":999,"section":"Viewer"}""";
                Verify(old, shouldSave:true);
                Verify(invalid, shouldSave:false);
                Verify("{ damaged", shouldSave:false);

                void Verify(string source,bool shouldSave)
                {
                    File.WriteAllText(filename,source);
                    // SPB-07E.2 added the optional writer gate to the constructor; reflection does not fill optional parameters.
                    var settings=Activator.CreateInstance(type,[path,null])!;
                    _=type.GetMethod("Load")!.Invoke(settings,null);
                    _=type.GetMethod("Save")!.Invoke(settings,[Enum.Parse(section,"Library"),null,null,null]);
                    var actual=File.ReadAllText(filename);
                    Check(shouldSave?actual.Contains("\"schemaVersion\":2"):actual==source,"legacy/unknown/damaged layout handling");
                }
            });
        }

        /// <summary>Feed vybraný v Knihovně předvyplní rozsah Vyhledávání a analýz; „Všechny feedy“ ho zruší.</summary>
        private async Task CheckWorkingFeed(MainForm app)
        {
            var bar=Find<Control>(_screen,"WorkingFeedBar");
            var search=Field<Control>(_screen,"_search");
            var analysis=Field<Control>(_screen,"_analysis");
            Check(!bar.Visible,"working feed bar hidden in Library");
            Click(_screen,"NavigateSearch");
            await Until(()=>bar.Visible && Find<Label>(_screen,"WorkingFeedText").Text.Contains("Ateliér Orion",StringComparison.Ordinal),"working feed shown");
            Check(Field<Label>(search,"_scopeText").Text.StartsWith("Ateliér Orion",StringComparison.Ordinal),
                "search scope prefilled with working feed: "+Field<Label>(search,"_scopeText").Text);
            await CapturePolish(app,"01b-pracovni-feed");
            Click(_screen,"NavigateAnalysis");
            SelectTab(_screen,"AnalyticsWorkspaces","Duplicity");
            Check(Find<Label>(Field<Control>(analysis,"duplicates"),"DuplicatesSummary").Text.StartsWith("Rozsah: Ateliér Orion",StringComparison.Ordinal),
                "duplicates scope prefilled");
            Check(Field<object?>(Field<Control>(analysis,"history"),"workingFeed") is not null,"history knows working feed");
            Click(_screen,"ClearWorkingFeed");
            await Until(()=>!bar.Visible,"working feed cleared");
            Click(_screen,"NavigateSearch");
            Check(Field<Label>(search,"_scopeText").Text.StartsWith("Feedy:",StringComparison.Ordinal),"search scope back to all feeds");
            SelectTab(_screen,"AnalyticsWorkspaces","Porovnání feedů");
            Passed.Add("Working feed from Library prefills Search, Duplicates and History scope and clears to all feeds");
        }

        private static void SelectOrion(DataGridView grid,int column=1)
        {
            int row=grid.Rows.Cast<DataGridViewRow>().First(r=>r.Cells[column].Value?.ToString()?.StartsWith("Ateliér Orion")==true).Index;
            SelectRow(grid,row);
        }

        private async Task CapturePolish(Form form,string name)
        {
            await Capture(form,name);
            DpiImages.Add(name+".png",form.DeviceDpi);
        }
    }
}
