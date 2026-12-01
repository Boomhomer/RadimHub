using System.Reflection;
using System.Text.Json;
using RadimHub.Core;
using RadimHub.Contracts;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private sealed partial class MappingJourney
    {
        public List<LayoutMeasurement> Measurements { get; } = [];
        public sealed record LayoutMeasurement(string Case, int Dpi, Size Screen, Size Window, Size Tree, Size Targets,
            int TopDifference, int BottomDifference, int Workspace, int MappingArea, int Preview);

        public async Task VerifyH21(string mode)
        {
            bool legacy = mode.Contains("legacy", StringComparison.Ordinal);
            bool baseline = mode.StartsWith("baseline", StringComparison.Ordinal);
            bool reopened = mode == "reopen";
            if (legacy)
            {
                string path = new HubPaths(_root).ModuleDirectory("XmlFeedExplorer");
                Directory.CreateDirectory(path);
                File.WriteAllText(Path.Combine(path, "workspace.json"), """
                    {"schemaVersion":2,"section":"Mapping","layout":{"Panels":{"MappingEditorSources":{"FirstPercent":47,"HideFirst":false,"HideSecond":false},"MappingEditorResults":{"FirstPercent":66,"HideFirst":false,"HideSecond":false}},"Tables":{"MappingTargets":[{"Key":"selector","Width":310,"Visible":true}]},"ViewerPageSize":15}}
                    """);
            }
            await OpenShell(reopen: reopened);
            if (!reopened)
            {
                await PrepareH21();
                Click(_screen, "MappingRefresh");
                await Until(() => HasRow(Grid(_screen,"MappingFeeds"),2,"Koncepty · 1"),"synthetic mapping draft listed");
            }
            Select(Grid(_screen, "MappingFeeds"), 0, "Ateliér Orion · svítidla");
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, expectProfile: true);
                var vertical = Find<SplitContainer>(editor,"MappingEditorResults");
                var horizontal = Find<SplitContainer>(editor,"MappingEditorSources");
                if (reopened)
                {
                    Check(Find<CheckBox>(editor,"MappingHideMapped").Checked &&
                        Find<ComboBox>(editor,"MappingTreeMode").SelectedIndex==1 &&
                        SavedRatio(vertical)==69 && SavedRatio(horizontal)==44 &&
                        !vertical.Panel2Collapsed && Grid(editor,"MappingTargets").Columns["selector"]!.Width==310,
                        "restored checkbox, mode, customized splitters, preview and columns");
                    await Until(() => Find<TreeView>(editor,"MappingSourceTree").Nodes.Count > 0,"reopened sample loaded");
                    Click(editor,"MappingCloseEditor");
                    return;
                }
                var area = Screen.FromControl(editor).WorkingArea;
                editor.Bounds = new Rectangle(area.Location,
                    new(Math.Min(1366, area.Width), Math.Min(768, area.Height)));
                ExpandRecord(editor);
                await Measure(editor, "normal", verify: !baseline);
                await Capture(editor, "normal-light");
                editor.WindowState = FormWindowState.Maximized;
                await Measure(editor, "maximized", verify: !baseline);
                await Capture(editor, "maximized-light");
                if (!baseline)
                {
                    Check(SavedRatio(horizontal) == (legacy ? 47 : 50) && SavedRatio(vertical)==78,
                        "default and legacy splitters");
                    if (legacy)
                        Check(Grid(editor,"MappingTargets").Columns["selector"]!.Width==310,"unrelated column setting restored");
                    if (!legacy) await CheckMappedNodes(editor);
                    await CheckSplitters(editor, horizontal, vertical);
                    if (legacy)
                    {
                        Find<CheckBox>(editor,"MappingHideMapped").Checked=true;
                        Choose(Find<ComboBox>(editor,"MappingTreeMode"),"Ukázková data");
                    }
                    else
                    {
                        editor.WindowState=FormWindowState.Maximized;
                        await Task.Delay(150);
                        MoveSplitter(horizontal,50);
                        MoveSplitter(vertical,78);
                    }
                }
                Click(editor, "MappingCloseEditor");
            });
            if (!baseline && !legacy && !reopened)
            {
                shell.SetTheme(HubTheme.Dark);
                await DriveModal(_screen,"MappingOpenEditor","MappingEditor",async editor =>
                {
                    await Ready(editor, expectProfile:true);
                    editor.WindowState=FormWindowState.Maximized;
                    ExpandRecord(editor);
                    await Measure(editor,"maximized-dark",verify:true);
                    await Capture(editor,"maximized-dark");
                    Find<CheckBox>(editor,"MappingHideMapped").Checked=true;
                    ExpandRecord(editor);
                    var tree = Find<TreeView>(editor,"MappingSourceTree");
                    tree.TopNode!.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "Sada" }).Expand();
                    await Capture(editor,"filtered-dark");
                    Click(editor,"MappingCloseEditor");
                });
            }
            await _module.ShutdownAsync(CancellationToken.None);
            if (legacy || reopened)
            {
                using var settings = JsonDocument.Parse(File.ReadAllText(Path.Combine(
                    new HubPaths(_root).ModuleDirectory("XmlFeedExplorer"),"workspace.json")));
                Check(settings.RootElement.GetProperty("layout").GetProperty("ViewerPageSize").GetInt32()==15,
                    "unrelated viewer setting survives layout migration and restart");
            }
            if (reopened) Passed.Add("Restart restored the filter, sample mode, splitters, open preview, and unrelated settings.");
            else File.WriteAllText(Path.Combine(output,"restart-directory.txt"),Path.GetFileName(_root));
        }

        private async Task PrepareH21()
        {
            await File.WriteAllTextAsync(_fixture, H21Fixture);
            var snapshot = await Acquire();
            var catalog = _scheduler.Catalog;
            var schema = catalog.ReadSemanticSchema();
            var mapper = _scheduler.CreateMapping();
            var profile = await mapper.ProfileSnapshotAsync(_feed, snapshot.AcquisitionId!.Value);
            var path = profile.Paths.Single(p => p.Path.LocalName == "polozka").Path.Canonical;
            catalog.SaveEditorDraft(_feed, null, new(path, new() { ["t"] = "urn:radimhub:h21" },
                [Bind("gtin","EAN"), Bind("description","Sada"), Bind("brand","t:Kod"),
                 Bind("net_width","Rozmery",0),Bind("net_height","Rozmery",1)]), []);

            MappingField Bind(string key,string selector,int? axis=null)
            {
                var field=schema.Fields.Single(f=>f.Key==key);
                var units=axis is int index ? new UnitNormalization(field.EffectiveTarget!,[new(UnitSourceKind.Inline)],
                    Split:new("x",[DimensionAxis.Width,DimensionAxis.Height,DimensionAxis.Depth],index,DimensionUnits.PerComponent)) : null;
                return new(field.Id,field.Name,selector,field.Category,Policy:Multiplicity.First,Type:field.Type,Normalization:units);
            }
        }

        private static string H21Fixture => "<katalog xmlns:t='urn:radimhub:h21'><cenik>" +
            string.Concat(Enumerable.Range(1, 16).Select(i => $"<polozka><EAN>85910000{i:00000}</EAN>" +
                "<Popis jazyk='cs'>Ukázka</Popis><Rozmery>120 mm x 80 mm x 25 mm</Rozmery>" +
                "<Sada><Napeti>12 V</Napeti><Kapacita>4000 mAh</Kapacita></Sada>" +
                "<t:Kod>NS</t:Kod><Kod>bez NS</Kod><Polozka>1</Polozka><Polozka>2</Polozka>" +
                string.Concat(Enumerable.Range(1, 28).Select(n => $"<Udaje{n:00}>Hodnota {n}</Udaje{n:00}>")) +
                "</polozka>")) + "</cenik></katalog>";

        private static void ExpandRecord(Form editor)
        {
            var tree = Find<TreeView>(editor, "MappingSourceTree");
            var root = tree.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "katalog" });
            root.Expand();
            var list = root.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "cenik" });
            list.Expand();
            var record = list.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "polozka" });
            record.Expand();
            tree.TopNode = record;
        }

        private async Task Measure(Form editor, string name, bool verify)
        {
            await Task.Delay(150);
            var tree = Find<TreeView>(editor, "MappingSourceTree");
            var targets = Grid(editor, "MappingTargets");
            var split = Find<SplitContainer>(editor, "MappingEditorResults");
            var left = tree.RectangleToScreen(tree.ClientRectangle);
            var right = targets.RectangleToScreen(targets.ClientRectangle);
            var sample = new LayoutMeasurement(name, editor.DeviceDpi, Screen.FromControl(editor).WorkingArea.Size, editor.Size,
                left.Size, right.Size, Math.Abs(left.Top-right.Top), Math.Abs(left.Bottom-right.Bottom), split.Height,
                split.Panel1.Height, split.Panel2Collapsed ? 0 : split.Panel2.Height);
            Measurements.Add(sample);
            if (verify)
            {
                var filter = Find<CheckBox>(editor, "MappingHideMapped");
                Check(filter.Visible && filter.Parent!.ClientRectangle.Contains(filter.Bounds),
                    $"filter is visible in the source toolbar ({name})");
                Check(left.Height >= editor.LogicalToDeviceUnits(225) &&
                    sample.TopDifference <= 4 && sample.BottomDifference <= 4, $"aligned visible work areas {sample}");
                Check(sample.Preview == 0 || (double)sample.MappingArea / sample.Workspace is >= .74 and <= .81,
                    $"compact preview {sample}");
            }
        }

        private static int SavedRatio(SplitContainer split)
        {
            var preference=split.GetType().GetProperty("Preference")!.GetValue(split)!;
            return (int)preference.GetType().GetProperty("FirstPercent")!.GetValue(preference)!;
        }

        private async Task CheckSplitters(Form editor,SplitContainer horizontal,SplitContainer vertical)
        {
            Click(editor,"MappingTogglePreview");
            await Until(()=>vertical.Panel2Collapsed,"hide preview");
            await Measure(editor,"preview-hidden",verify:true);
            Click(editor,"MappingToggleSource");
            Check(horizontal.Panel1Collapsed && Grid(editor,"MappingTargets").Visible,"source collapse leaves targets available");
            Click(editor,"MappingToggleSource");
            Click(editor,"MappingTogglePreview");
            await Until(()=>!vertical.Panel2Collapsed,"show preview");
            MoveSplitter(horizontal,44);
            MoveSplitter(vertical,69);
            Check(SavedRatio(horizontal)==44 && SavedRatio(vertical)==69,"splitter movement is saved");
            Click(editor,"MappingRunPreview");
            await Until(() => Grid(editor,"MappingPreviewRows").Rows.Count >= 3, "enlarged preview displays mapped rows");
            await Capture(editor,"expanded-preview");
            var area=Screen.FromControl(editor).WorkingArea;
            editor.WindowState=FormWindowState.Normal;
            editor.Bounds=new Rectangle(area.Location,
                new(Math.Min(1180,area.Width),Math.Min(720,area.Height)));
            await Measure(editor,"resized-custom",verify:false);
            var resized=Measurements[^1];
            Check(resized.Tree.Height>100 && resized.TopDifference<=4 && resized.BottomDifference<=4,"custom layout stays aligned after resize");
            Passed.Add("Both splitters, panel toggles and alignment after resizing.");
        }

        private static void MoveSplitter(SplitContainer split,int ratio)
        {
            bool vertical=split.Orientation==Orientation.Vertical;
            int space=(vertical?split.ClientSize.Width:split.ClientSize.Height)-split.SplitterWidth;
            int distance=(int)Math.Round(space*ratio/100d);
            int x=vertical?distance:0, y=vertical?0:distance;
            split.OnSplitterMoving(new(x,y,x,y));
            split.SplitterDistance=distance;
            if (SavedRatio(split)!=ratio)
                split.OnSplitterMoved(new(x,y,x,y));
        }

        private async Task CheckMappedNodes(Form editor)
        {
            var tree=Find<TreeView>(editor,"MappingSourceTree");
            var pane=Find<Control>(editor,"MappingTreePane");
            var structuralPath=pane.GetType().GetMethod("StructuralPath")!;
            var targets=Grid(editor,"MappingTargets");
            var filter=Find<CheckBox>(editor,"MappingHideMapped");
            var modes=Find<ComboBox>(editor,"MappingTreeMode");
            PathStatistics? Stats(TreeNode node)=>(PathStatistics?)structuralPath.Invoke(pane,[node]);
            IEnumerable<TreeNode> Nodes(TreeNodeCollection source)
            {
                foreach(TreeNode node in source)
                {
                    if(Stats(node)!=null) yield return node;
                    foreach(var nested in Nodes(node.Nodes)) yield return nested;
                }
            }
            TreeNode[] Visible(string name,string uri="") => Nodes(tree.Nodes).Where(n=>Stats(n)!.Path is var path &&
                path.Kind==NodeKind.Element && path.LocalName==name && path.NamespaceUri==uri).ToArray();
            TreeNode Node(string name,string uri="") => Visible(name,uri).First();
            bool Marked(TreeNode node,params string[] destinations) =>
                node.ToolTipText.Contains("Přiřazeno k ·",StringComparison.Ordinal) &&
                destinations.All(target=>node.ToolTipText.Contains(target,StringComparison.Ordinal));
            void Assign(string node,string target)
            {
                Select(targets,1,target);
                tree.SelectedNode=Node(node);
                Click(editor,"MappingAssignNode");
            }
            async Task Remove(string target)
            {
                Select(targets,1,target);
                var accepted=Answer("Odebrat vazbu",6);
                Click(editor,"MappingRemoveBinding");
                await accepted;
            }

            ExpandRecord(editor);
            Check(!filter.Checked && Marked(Node("EAN"),"EAN / GTIN"),"saved mapping is visible on first open");
            Check(Marked(Node("Rozmery"),"Šířka netto","Výška netto"),"one XML value supplies both split dimensions");
            Check(Marked(Node("Kod","urn:radimhub:h21"),"Značka") && !Marked(Node("Kod")),
                "namespace identity distinguishes otherwise identical names");
            Assign("Popis","Název");
            Check(Marked(Node("Popis"),"Název"),"new assignment marks immediately");
            Assign("Popis","Krátký popis");
            Check(Marked(Node("Popis"),"Název","Krátký popis"),"tooltip lists both targets");
            await Remove("Krátký popis");
            Check(Marked(Node("Popis"),"Název") && !Marked(Node("Popis"),"Krátký popis"),
                "removing one of two assignments keeps the other");
            Select(targets,1,"Název");
            await DriveModal(editor,"MappingEditBinding","MappingBindingDialog",dialog =>
            {
                Find<TextBox>(dialog,"BindingSelector").Text="Kod";
                Click(dialog,"MappingBindingApply");
                return Task.CompletedTask;
            });
            Check(!Marked(Node("Popis")) && Marked(Node("Kod"),"Název"),"selector change moves the marker");
            await Remove("Název");
            Check(!Marked(Node("Kod")) && Marked(Node("Kod","urn:radimhub:h21"),"Značka"),"last assignment clears only the right marker");

            Node("Sada").Expand();
            Choose(Find<ComboBox>(editor,"MappingTargetGroup"),"Další");
            var parameterTarget=Select(targets,1,"Produktové parametry");
            await DriveModal(()=>DropNode(Stats(Node("Napeti"))!,targets,Position(parameterTarget,targets)),
                "MappingProductParameters",async collection=>
            {
                Form? detail=null;
                await Until(()=>(detail=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Name=="MappingBindingDialog"))!=null,
                    "parameter binding from source");
                Find<TextBox>(detail!,"ParameterName").Text="Napětí sady";
                Click(detail!,"MappingBindingApply");
                await Until(()=>Grid(collection,"MappingParameterRows").RowCount==1,"added parameter");
                Click(collection,"MappingParameterApply");
            });
            Check(Marked(Node("Napeti"),"Produktové parametry","Napětí sady") && !Marked(Node("Kapacita")),
                "parameter marks its own source path");
            await EditParameterCollection(async collection=>
            {
                Select(Grid(collection,"MappingParameterRows"),0,"Napětí sady");
                await DriveModal(collection,"MappingParameterEdit","MappingBindingDialog",dialog=>
                {
                    Find<TextBox>(dialog,"BindingSelector").Text="Sada/Kapacita";
                    Find<TextBox>(dialog,"ParameterName").Text="Kapacita sady";
                    Click(dialog,"MappingBindingApply");
                    return Task.CompletedTask;
                });
            });
            Check(!Marked(Node("Napeti")) && Marked(Node("Kapacita"),"Kapacita sady"),"parameter edit updates source and tooltip");
            await EditParameterCollection(collection=>
            {
                Select(Grid(collection,"MappingParameterRows"),0,"Kapacita sady");
                Click(collection,"MappingParameterRemove");
                return Task.CompletedTask;
            });
            Check(!Marked(Node("Kapacita")),"removing parameter clears the marker");
            Choose(Find<ComboBox>(editor,"MappingTargetGroup"),"Všechny skupiny");

            filter.Checked=true;
            Check(Visible("EAN").Length==0 && Visible("Kod","urn:radimhub:h21").Length==0 &&
                Visible("Kod").Length==1 && Marked(Node("Sada"),"Dlouhý popis") && Visible("Napeti").Length==1,
                "filter hides mapped leaves and keeps the mapped parent of unmapped nodes");
            Find<TextBox>(editor,"MappingSourceSearch").Text="EAN";
            Check(Find<ComboBox>(editor,"MappingStructureMatches").Items.Count==1,"filtered path is excluded from search");
            Check(ReferenceEquals(Reveal(editor,"Napeti"),tree.SelectedNode) && Stats(tree.SelectedNode!)!.Path.LocalName=="Napeti",
                "search can reveal an unmapped descendant of a mapped node");
            Find<TextBox>(editor,"MappingSourceSearch").Clear();
            await Measure(editor,"filtered-structure",verify:true);
            await Capture(editor,"filtered-light");
            Choose(modes,"Ukázková data");
            await Until(()=>Visible("Polozka").Length==2,"two repeated sample nodes");
            Check(Visible("EAN").Length==0 && Marked(Node("Sada"),"Dlouhý popis"),"sample uses the same filter and markers");
            await Measure(editor,"filtered-sample",verify:true);
            await Capture(editor,"sample-light");
            filter.Checked=false;
            Check(Marked(Node("EAN"),"EAN / GTIN"),"mapped sample values reappear");
            filter.Checked=true;
            DropNode(Stats(Node("Polozka"))!,targets,Position(Select(targets,1,"Model"),targets));
            Check(Visible("Polozka").Length==0,"drag-and-drop with active filter hides both mapped sample occurrences");
            filter.Checked=false;
            Check(Visible("Polozka").Length==2 && Visible("Polozka").All(n=>Marked(n,"Model")),"both occurrences show the same canonical binding");
            Choose(modes,"Struktura");
            // Return the editor to the clean draft through its normal save path.
            Click(editor,"MappingSaveDraft");
            await Until(()=>!Find<Button>(editor,"MappingSaveDraft").Enabled && !Find<Button>(editor,"MappingCancel").Enabled,
                "mapping changes are saved");
            Passed.Add("Live indicators, multi-target tooltips, dimension components, parameter CRUD, filtering, search and sample drag-and-drop.");

            Task EditParameterCollection(Func<Form,Task> edit)
            {
                Select(targets,1,"Produktové parametry");
                return DriveModal(editor,"MappingEditBinding","MappingProductParameters",async collection=>
                {
                    await edit(collection);
                    Click(collection,"MappingParameterApply");
                });
            }
        }
    }
}
