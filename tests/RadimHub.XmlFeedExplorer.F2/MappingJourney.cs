using System.Drawing.Imaging;
using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginMapping(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell) return;
        Application.Idle -= BeginMapping;
        Control.CheckForIllegalCrossThreadCalls = true;
        var hardening = Environment.GetEnvironmentVariable("RADIMHUB_F41_EVIDENCE");
        string output = Path.GetFullPath(hardening ?? Environment.GetEnvironmentVariable("RADIMHUB_F4_EVIDENCE")!);
        Directory.CreateDirectory(output);
        try
        {
            var run = new MappingJourney(shell, output);
            if (Environment.GetEnvironmentVariable("RADIMHUB_H21_MODE") is { } h21) await run.VerifyH21(h21);
            else if (Environment.GetEnvironmentVariable("RADIMHUB_H2_REOPEN")=="1") await run.VerifyReopenedLayout();
            else if (hardening == null) await run.Verify();
            else await run.VerifyHardening();
            bool restarted = Environment.GetEnvironmentVariable("RADIMHUB_H2_REOPEN")=="1" ||
                Environment.GetEnvironmentVariable("RADIMHUB_H21_MODE") is "reopen" or "h3-reopen";
            string result=restarted?"restart-result.json":"result.json";
            File.WriteAllText(Path.Combine(output, result), JsonSerializer.Serialize(new
            {
                Process = Environment.ProcessPath,
                Build = typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                shell.DeviceDpi,
                Tests = run.Passed,
                Images = run.Images,
                Layout = run.Measurements
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failed.txt"), error.ToString());
            Environment.ExitCode = 1;
        }
        finally { if (!shell.IsDisposed) shell.Close(); }
    }

    private sealed partial class MappingJourney(MainForm shell, string output)
    {
        private readonly string _root = SessionDirectory(output);
        private readonly Guid _feed = Guid.NewGuid();
        private readonly Guid _otherFeed = Guid.NewGuid();
        private Control _screen = null!;
        private UpdateScheduler _scheduler = null!;
        private IModule _module = null!;
        private string _fixture = "";
        public List<string> Passed { get; } = [];
        public List<string> Images { get; } = [];

        public async Task Verify()
        {
            await OpenShell();
            await FirstEditor();
            await Schema();
            await Editor();
            await LaterSnapshot();
            await SetLayoutPreferences();
            await Shutdown();
            File.WriteAllText(Path.Combine(output,"restart-directory.txt"),Path.GetFileName(_root));
        }

        private static string SessionDirectory(string output)
        {
            if(Environment.GetEnvironmentVariable("RADIMHUB_H2_REOPEN")!="1" &&
                Environment.GetEnvironmentVariable("RADIMHUB_H21_MODE") is not ("reopen" or "h3-reopen"))
                return Path.Combine(output,"session-"+Guid.NewGuid().ToString("N"));
            string directory=File.ReadAllText(Path.Combine(output,"restart-directory.txt"));
            if(!directory.StartsWith("session-",StringComparison.Ordinal) || !Guid.TryParseExact(directory[8..],"N",out _))
                throw new InvalidDataException("Unexpected workspace directory");
            return Path.Combine(output,directory);
        }

        private async Task OpenShell(bool reopen=false)
        {
            Directory.CreateDirectory(_root);
            _fixture = Path.Combine(_root, "svitidla.xml");
            if(!reopen) await File.WriteAllTextAsync(_fixture, Xml("name"));
            var storage = new HubPaths(_root);
            var host = Field<ModuleHost>(shell, "_host");
            SetField(host, "_paths", storage);
            var settings = new ShellSettingsStore(storage.ShellDirectory);
            settings.Load();
            SetField(shell, "_settingsStore", settings);
            shell.WindowState = FormWindowState.Normal;
            shell.Location = new(22, 22);
            shell.ClientSize = new(1410, 820);
            shell.SetTheme(HubTheme.Light);
            shell.OpenModule("XmlFeedExplorer");
            _module = Field<Dictionary<string, IModule>>(host, "_modules")["XmlFeedExplorer"];
            _screen = _module.Screen;
            await Until(() => (_scheduler = Field<UpdateScheduler>(_screen, "_scheduler")) is not null, "mapping scheduler ready");
            if(!reopen) await Task.Run(() =>
            {
                var group = new FeedGroup(Guid.NewGuid(), "Ukázkové zdroje");
                _scheduler.Catalog.SaveGroup(group);
                _scheduler.Catalog.SaveFeed(new(_feed, "Ateliér Orion · svítidla", [new(Guid.NewGuid(), SourceKind.File, _fixture)], [group.Id]));
                _scheduler.Catalog.SaveFeed(new(_otherFeed, "Dílna Atlas · doplňky", [new(Guid.NewGuid(), SourceKind.File, _fixture)], [group.Id]));
                return _scheduler.CreateMapping();
            });
            if(!reopen) await Acquire();
            Click(_screen, "NavigateMapping");
            await Until(() => Grid(_screen, "MappingFeeds").RowCount == 2, "feed mapping overview");
        }

        private async Task SetLayoutPreferences()
        {
            Click(_screen,"NavigateViewer");
            Choose(Find<ComboBox>(_screen,"ViewerTreeMode"),"Ukázková data");
            Click(_screen,"NavigateMapping");
            Select(Grid(_screen,"MappingFeeds"),0,"Ateliér Orion · svítidla");
            await DriveModal(_screen,"MappingOpenEditor","MappingEditor",editor=>
            {
                Choose(Find<ComboBox>(editor,"MappingTreeMode"),"Ukázková data");
                Click(editor,"MappingToggleSource");
                Click(editor,"MappingTogglePreview");
                Click(editor,"MappingCloseEditor");
                return Task.CompletedTask;
            });
        }

        public async Task VerifyReopenedLayout()
        {
            await OpenShell(reopen:true);
            Click(_screen,"NavigateViewer");
            Check(Find<ComboBox>(_screen,"ViewerTreeMode").SelectedIndex==1,"viewer sample mode survived restart");
            Click(_screen,"NavigateMapping");
            Select(Grid(_screen,"MappingFeeds"),0,"Ateliér Orion · svítidla");
            await DriveModal(_screen,"MappingOpenEditor","MappingEditor",editor=>
            {
                Check(Find<ComboBox>(editor,"MappingTreeMode").SelectedIndex==1 &&
                    Find<SplitContainer>(editor,"MappingEditorSources").Panel1Collapsed &&
                    Find<SplitContainer>(editor,"MappingEditorResults").Panel2Collapsed,"mapping mode and panel visibility survived restart");
                Click(editor,"MappingCloseEditor");
                return Task.CompletedTask;
            });
            await _module.ShutdownAsync(CancellationToken.None);
            Passed.Add("A second Shell process restored both XML tree modes and the mapping panel visibility.");
        }

        private Task<Acquisition> Acquire() => new FeedAcquirer(_scheduler.Catalog,
            new WorkerClient(Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe"))).AcquireAsync(_feed);

        private async Task FirstEditor()
        {
            Select(Grid(_screen, "MappingFeeds"), 0, "Ateliér Orion · svítidla");
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Until(() => Grid(editor, "MappingTargets").RowCount == 40, "defaults before visiting schema management");
                // Snapshot bez profilu se analyzuje sám, bez samostatného tlačítka.
                await Until(() => Find<ComboBox>(editor, "MappingRecordCandidates").Items.Count > 0, "record candidates after automatic analysis");
                Check(Find<ComboBox>(editor, "MappingSnapshot").Text.StartsWith("Nejnovější · ", StringComparison.Ordinal) &&
                    !Find<Button>(editor, "MappingAnalyze").Visible, "latest snapshot analysed automatically");
                Choose(Find<ComboBox>(editor, "MappingRecordCandidates"), "/catalog/product");
                SelectTab(editor, "MappingSourceTabs", "Návrhy vazeb");
                await Until(() => HasRow(Grid(editor, "MappingSuggestions"), 0, "EAN / GTIN"), "EAN alias in first editor");
                SelectTab(editor, "MappingSourceTabs", "Strom XML");
                var targets=Grid(editor,"MappingTargets");
                targets.ClearSelection();
                Reveal(editor,"@code");
                await DriveModal(editor,"MappingAssignNode","MappingChooseTarget",choice=>
                {
                    Find<TextBox>(choice,"MappingChooseTargetSearch").Text="Identifikace";
                    var fields=Grid(choice,"MappingChooseTargetFields");
                    Check(fields.RowCount==4,"target picker filters by group");
                    Select(fields,0,"EAN / GTIN");
                    Click(choice,"MappingChooseTargetApply");
                    return Task.CompletedTask;
                });
                Check(HasRow(targets,3,"@code"),"assignment without a preselected target");
                Select(targets,1,"Značka");
                Reveal(editor,"brand");
                Click(editor,"MappingAssignNode");
                Check(HasRow(targets,3,"ns1:brand"),"assignment to a preselected target");
                var modes=Find<ComboBox>(editor,"MappingTreeMode");
                Choose(modes,"Ukázková data");
                var tree=Find<TreeView>(editor,"MappingSourceTree");
                await Until(()=>tree.Nodes.Count==1 && tree.Nodes[0].Nodes.Cast<TreeNode>()
                    .Any(n=>n.Text.Contains("000041",StringComparison.Ordinal)), "first occurrence comes from the same record");
                Click(editor,"MappingSampleNext");
                await Until(()=>tree.Nodes.Count==1 && tree.Nodes[0].Nodes.Cast<TreeNode>()
                    .Any(n=>n.Text.Contains("000042",StringComparison.Ordinal)), "next actual record");
                var nodes=tree.Nodes[0].Nodes.Cast<TreeNode>().ToArray();
                Check(!nodes.Any(n=>n.Text.Contains("PouzePrvni",StringComparison.Ordinal)) &&
                    nodes.Any(n=>n.Text.Contains("[Prázdná hodnota]",StringComparison.Ordinal)) &&
                    nodes.Any(n=>n.Text.Contains("lampa A2",StringComparison.Ordinal)),
                    "sample distinguishes missing and empty and does not mix records");
                var images=nodes.Single(n=>n.Text.EndsWith("images",StringComparison.Ordinal));
                Check(!images.IsExpanded,"nested sample nodes start collapsed");
                images.Expand();
                Check(images.Nodes.Cast<TreeNode>().Count(n=>n.Text.Contains(".png",StringComparison.Ordinal))==2,
                    "every repeated image occurrence is available separately");
                var dataNode=nodes.Single(n=>n.Text.Contains("Napeti",StringComparison.Ordinal));
                var pane=Find<Control>(editor,"MappingTreePane");
                var structural=pane.GetType().GetMethod("StructuralPath")!.Invoke(pane,[dataNode]);
                Check(structural is PathStatistics {Path.LocalName:"Napeti"},"sample resolves to the registered structural identity");
                await Capture(editor,"08-ukazkova-data-svetly");
                Choose(Find<ComboBox>(editor,"MappingTargetGroup"),"Další");
                var row=Select(targets,1,"Produktové parametry");
                await DriveModal(()=>DropNode(structural!,targets,Position(row,targets)),"MappingProductParameters",async collection=>
                {
                    var detail=await ParameterDialog();
                    Find<TextBox>(detail,"ParameterName").Text="Napětí";
                    Find<TextBox>(detail,"ParameterUnit").Text="V";
                    Click(detail,"MappingBindingApply");
                    var entries=Grid(collection,"MappingParameterRows");
                    await Until(()=>entries.RowCount==1,"first parameter added");
                    Click(collection,"MappingParameterApply");
                });
                var next=nodes.Single(n=>n.Text.Contains("Kapacita",StringComparison.Ordinal));
                var nextIdentity=pane.GetType().GetMethod("StructuralPath")!.Invoke(pane,[next]);
                row=Select(targets,1,"Produktové parametry");
                await DriveModal(()=>DropNode(nextIdentity!,targets,Position(row,targets)),"MappingProductParameters",async collection=>
                {
                    var detail=await ParameterDialog();
                    Find<TextBox>(detail,"ParameterName").Text="Kapacita";
                    Click(detail,"MappingBindingApply");
                    var entries=Grid(collection,"MappingParameterRows");
                    await Until(()=>entries.RowCount==2,"second drop appends to the collection");
                    Select(entries,0,"Kapacita");
                    Click(collection,"MappingParameterUp");
                    Check(Equals(entries.Rows[0].Cells[0].Value,"Kapacita"),"parameter order can be changed");
                    await Capture(collection,"09-kolekce-parametru");
                    Click(collection,"MappingParameterApply");
                });
                Choose(Find<ComboBox>(editor,"MappingTargetGroup"),"Všechny skupiny");
                Click(editor,"MappingRunPreview");
                await Until(()=>HasRow(Grid(editor,"MappingPreviewRows"),1,"Napětí") &&
                    HasRow(Grid(editor,"MappingPreviewRows"),1,"Kapacita"),"both parameters appear in the preview");
                SelectTab(editor,"MappingSourceTabs","Návrhy vazeb");
                var confident=Find<Button>(editor,"MappingAcceptConfident");
                await Until(()=>confident.Enabled,"confident suggestions offered");
                int offered=int.Parse(confident.Text[(confident.Text.IndexOf('(')+1)..confident.Text.IndexOf(')')]);
                int Bound()=>targets.Rows.Cast<DataGridViewRow>().Count(r=>r.Cells[3].Value?.ToString() is { Length: > 0 } s && s!="—");
                int boundBefore=Bound();
                await Capture(editor,"11-jiste-navrhy");
                Click(editor,"MappingAcceptConfident");
                Check(offered>0 && Bound()==boundBefore+offered && !confident.Enabled && _scheduler.Catalog.Revisions(_feed).Count==0,
                    "confident suggestions accepted at once into the unsaved draft");
                SelectTab(editor,"MappingSourceTabs","Strom XML");
                Choose(modes,"Struktura");
                var discard = Answer("Zavřít editor", 6);
                Click(editor, "MappingCloseEditor");
                await discard;
            });
            Passed.Add("First editor has 40 fields and EAN suggestions. Source assignment, actual sample occurrences, repeated nodes, sample drop, append, reorder and parameter preview work.");

            static async Task<Form> ParameterDialog()
            {
                Form? result=null;
                await Until(()=>(result=Application.OpenForms.Cast<Form>().FirstOrDefault(f=>f.Name=="MappingBindingDialog"))!=null,
                    "parameter binding dialog after a drop");
                return result!;
            }
        }

        private async Task Schema()
        {
            SelectTab(_screen, "MappingTabs", "Sémantické schéma");
            var groups = Grid(_screen, "MappingSchemaGroups");
            await Until(() => groups.RowCount == 11 && Grid(_screen, "MappingSchemaFields").RowCount == 4, "product schema seed");
            await DriveModal(_screen, "MappingAddGroup", "MappingSchemaGroupDialog", form =>
            {
                Find<TextBox>(form, "MappingGroupName").Text = "Interní klasifikace";
                Click(form, "MappingDialogApply");
                return Task.CompletedTask;
            });
            await Until(() => groups.RowCount == 12, "custom schema group");
            Select(groups, 0, "Interní klasifikace");
            await DriveModal(_screen, "MappingAddField", "MappingSemanticFieldDialog", form =>
            {
                Find<TextBox>(form, "SemanticDisplayName").Text = "Kolekce";
                Find<TextBox>(form, "SemanticMachineKey").Text = "collection";
                Find<TextBox>(form, "SemanticCategory").Text = "classification";
                Find<TextBox>(form, "SemanticAliases").Text = "series";
                Click(form, "MappingDialogApply");
                return Task.CompletedTask;
            });
            var fields = Grid(_screen, "MappingSchemaFields");
            await Until(() => fields.RowCount == 1 && HasRow(fields, 0, "Kolekce"), "custom field created");
            Select(fields, 0, "Kolekce");
            await DriveModal(_screen, "MappingEditField", "MappingSemanticFieldDialog", form =>
            {
                Find<TextBox>(form, "SemanticDisplayName").Text = "Produktová kolekce";
                Click(form, "MappingDialogApply");
                return Task.CompletedTask;
            });
            await Until(() => HasRow(fields, 0, "Produktová kolekce"), "presentation rename");
            Passed.Add("Shared schema seeded once; custom group and field created and renamed through UI");
        }

        private async Task Editor()
        {
            SelectTab(_screen, "MappingTabs", "Mapovací profily");
            Select(Grid(_screen, "MappingFeeds"), 0, "Ateliér Orion · svítidla");
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, expectProfile: true);
                var candidate = Find<ComboBox>(editor, "MappingRecordCandidates");
                Choose(candidate, "/catalog/product ·");
                var targets = Grid(editor, "MappingTargets");
                var search = Find<TextBox>(editor, "MappingSourceSearch");
                var tree = Find<TreeView>(editor, "MappingSourceTree");
                Choose(Find<ComboBox>(editor, "MappingTargetGroup"), "Identifikace");
                search.Text = "code";
                Drop(Reveal(editor, "@code"),
                    Select(targets, 1, "EAN / GTIN"), targets);
                Check(HasRow(targets, 3, "@code"), "attribute drag and drop");

                Choose(Find<ComboBox>(editor, "MappingTargetGroup"), "Základní informace");
                search.Text = "name";
                Drop(Reveal(editor, "name"), Select(targets, 1, "Název"), targets);
                Check(HasRow(targets, 3, "ns1:name"), "namespace-aware element drag and drop");
                SelectTab(editor, "MappingSourceTabs", "Návrhy vazeb");
                var suggestions = Grid(editor, "MappingSuggestions");
                await Until(() => HasRow(suggestions, 0, "Značka"), "brand recommendations");
                Select(suggestions, 0, "Značka");
                Click(editor, "MappingAcceptSuggestion");
                Check(HasRow(targets, 3, "ns1:brand") && _scheduler.Catalog.Revisions(_feed).Count == 0, "suggestion changes current draft only");
                SelectTab(editor, "MappingSourceTabs", "Strom XML");
                Choose(Find<ComboBox>(editor, "MappingTargetGroup"), "Média");
                search.Text = "image";
                Drop(Reveal(editor, "{urn:radimhub:synthetic-f4}image"),
                    Select(targets, 1, "Galerie obrázků"), targets);
                Choose(Find<ComboBox>(editor, "MappingTargetGroup"), "Základní informace");
                Select(targets, 1, "Název");
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    SelectTab(binding, "MappingBindingTabs", "Transformace");
                    await DriveModal(binding, "MappingAddTransform", "MappingTransformDialog", transform =>
                    {
                        Click(transform, "MappingDialogApply");
                        return Task.CompletedTask;
                    });
                    await DriveModal(binding, "MappingAddTransform", "MappingTransformDialog", transform =>
                    {
                        Choose(Find<ComboBox>(transform, "MappingTransformKind"), "Velká písmena");
                        Click(transform, "MappingDialogApply");
                        return Task.CompletedTask;
                    });
                    Click(binding, "MappingBindingApply");
                });
                Select(targets, 1, "Barva");
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    Find<TextBox>(binding, "BindingSelector").Text = "ns1:parameters/ns1:parameter[ns1:key='Barva']/ns1:value[last()]";
                    await Capture(binding, "05-detail-vazby");
                    Click(binding, "MappingBindingApply");
                });
                Check(HasRow(targets, 3, "ns1:parameters/ns1:parameter[ns1:key='Barva']/ns1:value[last()]"), "manual predicate and last");
                search.Text = "ref";
                var reference = Reveal(editor, "ref");
                var zone = Find<Label>(editor, "MappingNewFieldDropZone");
                await DriveModal(() => Drop(reference, zone, new Point(30, 10)), "MappingSemanticFieldDialog", field =>
                {
                    Find<TextBox>(field, "SemanticDisplayName").Text = "Referenční označení";
                    Click(field, "MappingDialogApply");
                    return Task.CompletedTask;
                });
                await Until(() => HasRow(targets, 1, "Referenční označení") &&
                    !Find<Button>(editor, "MappingCancel").Enabled, "drop onto blank target creates a confirmed semantic definition");
                await DriveModal(editor, "MappingEditKeys", "MappingKeyDialog", keys =>
                {
                    Choose(Find<ComboBox>(keys, "MappingKeyCandidate"), "EAN / GTIN");
                    Click(keys, "MappingAddKey");
                    Choose(Find<ComboBox>(keys, "MappingKeyCandidate"), "Název");
                    Click(keys, "MappingAddKey");
                    Click(keys, "MappingApplyKeys");
                    return Task.CompletedTask;
                });

                search.Clear();
                var root = tree.Nodes.Cast<TreeNode>().Single();
                root.Expand();
                root.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "product" }).Expand();
                Choose(Find<ComboBox>(editor, "MappingTargetGroup"), "Všechny skupiny");
                Select(targets, 1, "Název");
                Click(editor, "MappingRunPreview");
                var preview = Grid(editor, "MappingPreviewRows");
                await Until(() => preview.RowCount == 18, "worker preview rows");
                Check(HasRow(preview, 3, "000041") && HasRow(preview, 3, "LAMPA A1") && HasRow(preview, 3, "Jantarová") &&
                    HasRow(preview, 2, "  lampa A1  "), "preview raw, transformed, zero-prefixed and conditional values");
                await Capture(editor, "03-editor-svetly");
                int nameRow = preview.Rows.Cast<DataGridViewRow>().First(r => Equals(r.Cells[1].Value, "Název")).Index;
                SelectRow(preview, nameRow);
                await DriveModal(editor, "MappingPreviewDetail", "MappingPreviewDetailDialog", async form =>
                {
                    await Capture(form, "06-puvodni-a-namapovane-hodnoty");
                    Click(form, "MappingPreviewDetailClose");
                });
                Click(editor, "MappingUseWithoutIndex");
                await Until(() => _scheduler.Catalog.Revisions(_feed).Any(r => r.Confirmed != null), "confirmed revision");
                var signed = _scheduler.Catalog.Revisions(_feed).Single(r => r.Confirmed != null);
                Check(_scheduler.Catalog.ReadMappingKeys(signed.RevisionId).Length == 2, "ordered composite key persists");
                await Until(() => _scheduler.Catalog.GetUpdatePolicy(_feed).Definition is { Mode: IndexMode.Semantic } d &&
                    d.RevisionId == signed.RevisionId, "saving without indexing selects the revision for the next update");
                Check(_scheduler.Catalog.ActiveGeneration(_feed) == null, "saving without indexing builds no index");
                Click(editor, "MappingCloseEditor");
            });
            await Until(() => HasRow(Grid(_screen, "MappingFeeds"), 2, "Potvrzeno"), "profiles after confirmation");
            await Capture(shell, "02-mapovaci-profily");
            SelectTab(_screen, "MappingTabs", "Sémantické schéma");
            Select(Grid(_screen, "MappingSchemaGroups"), 0, "Média");
            var fields = Grid(_screen, "MappingSchemaFields");
            await Until(() => fields.RowCount == 6, "media schema");
            Select(fields, 0, "Galerie obrázků");
            await Until(() => Grid(_screen, "MappingSchemaDependencies").RowCount == 1, "mapping dependency in schema");
            await Capture(shell, "01-semanticke-schema");
            SelectTab(_screen, "MappingTabs", "Mapovací profily");
            Passed.Add("Attribute and namespace-qualified element drops, blank-target field creation, suggestions, manual predicate and last(), worker preview, composite key and immutability");
        }

        private async Task LaterSnapshot()
        {
            shell.SetTheme(HubTheme.Dark);
            Select(Grid(_screen, "MappingFeeds"), 0, "Ateliér Orion · svítidla");
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, expectProfile: true);
                TreeNode root = Find<TreeView>(editor, "MappingSourceTree").Nodes.Cast<TreeNode>().Single();
                root.Expand();
                var record = root.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "product" });
                record.Expand();
                Check(record.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics
                    { Path.Kind: NodeKind.Attribute, Path.LocalName: "code" }).ToolTipText
                    .Contains("Přiřazeno k · EAN / GTIN", StringComparison.Ordinal), "confirmed revision restores source marker");
                Click(editor, "MappingRunPreview");
                await Until(() => Grid(editor, "MappingPreviewRows").RowCount == 18, "dark editor preview");
                await Capture(editor, "04-editor-tmavy");
                var modes=Find<ComboBox>(editor,"MappingTreeMode");
                Choose(modes,"Ukázková data");
                await Until(()=>Find<TreeView>(editor,"MappingSourceTree").Nodes.Count==1 &&
                    Find<TreeView>(editor,"MappingSourceTree").Nodes[0].Nodes.Cast<TreeNode>()
                    .Any(n=>n.Text.Contains("lampa A1",StringComparison.Ordinal)),"dark sample tree");
                await Capture(editor,"10-ukazkova-data-tmavy");
                Choose(modes,"Struktura");
                var editorSize = editor.Size;
                editor.Size = editor.MinimumSize;
                await Task.Delay(120);
                int treeHeight = Find<TreeView>(editor, "MappingSourceTree").ClientSize.Height;
                int targetHeight = Grid(editor, "MappingTargets").ClientSize.Height;
                Check(treeHeight > 24 && targetHeight > 90, $"minimum editor {editor.Size}: tree {treeHeight}px, targets {targetHeight}px");
                editor.Size = editorSize;
                Click(editor, "MappingCloseEditor");
            });
            await File.WriteAllTextAsync(_fixture, Xml("title"));
            await Acquire();
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, expectProfile: true);
                // Název je součást klíče, proto jeho chybějící cesta v novém snapshotu zůstává chybou.
                Check(HasRow(Grid(editor, "MappingTargets"), 0, "Chybí ve snapshotu") &&
                    Descendants(editor).OfType<Label>().Any(l => l.Text.Contains("povinné pole chybí ve snapshotu", StringComparison.Ordinal)),
                    "key field absent from the snapshot stays blocking");
                Check(!Find<Button>(editor, "MappingConfirm").Enabled, "indexing is not offered while a key field is missing");
                SelectTab(editor, "MappingResults", "Strukturální změny");
                Click(editor, "MappingCompareStructures");
                var changes = Grid(editor, "MappingStructuralChanges");
                await Until(() => changes.RowCount > 1, "changed structure");
                Check(HasRow(changes, 4, "Název"), "affected binding");
                await Capture(editor, "07-strukturni-zmeny");
                SelectTab(editor, "MappingResults", "Náhled hodnot");
                var snapshots = Find<ComboBox>(editor, "MappingSnapshot");
                snapshots.SelectedIndex = 1;
                await Ready(editor, expectProfile: true);
                Click(editor, "MappingRunPreview");
                snapshots.SelectedIndex = 0;
                await Ready(editor, expectProfile: true);
                Check(Grid(editor, "MappingPreviewRows").RowCount == 0, "previous preview discarded when selecting another snapshot");
                Click(editor, "MappingRunPreview");
                Click(editor, "MappingCancel");
                Click(editor, "MappingCloseEditor");
            });
            Passed.Add("Real structural comparison marks affected binding; rapid snapshot change drops stale preview; cancellation and editor join");
        }

        private async Task Shutdown()
        {
            Select(Grid(_screen, "MappingFeeds"), 0, "Dílna Atlas · doplňky");
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Until(() => !Find<Button>(editor, "MappingCancel").Enabled, "empty feed metadata");
                Check(Find<ComboBox>(editor, "MappingSnapshot").Items.Count == 0, "other feed does not inherit snapshot");
                await _module.ShutdownAsync(CancellationToken.None);
            });
            Passed.Add("Changing feed loads its own empty state; module shutdown closes editor and joins work");
        }

        private static string Xml(string title) => "<catalog xmlns:p='urn:radimhub:synthetic-f4'>" +
            string.Concat(Enumerable.Range(1, 10).Select(i =>
                $"<p:product code='{i + 40:000000}'><p:{title}>  lampa A{i}  </p:{title}><p:brand>Ateliér Orion</p:brand>" +
                $"<p:EAN>{i + 40:000000}</p:EAN><p:ref>Orion</p:ref><p:images><p:image>obrazek-01.png</p:image><p:image>obrazek-02.png</p:image></p:images>" +
                $"<p:Napeti>{i},1V</p:Napeti><p:Kapacita>8400 mAh</p:Kapacita><p:Prazdny/>"+
                (i==1?"<p:PouzePrvni>první</p:PouzePrvni>":"")+
                "<p:parameters><p:parameter><p:key>Barva</p:key><p:value>Modrá</p:value><p:value>Jantarová</p:value>" +
                "</p:parameter></p:parameters></p:product>")) + "</catalog>";

        private static async Task Ready(Form editor, bool expectProfile)
        {
            await Until(() => Find<ComboBox>(editor, "MappingSnapshot").SelectedIndex >= 0 &&
                !Find<Button>(editor, "MappingCancel").Enabled &&
                (Find<ComboBox>(editor, "MappingRecordCandidates").Items.Count > 0) == expectProfile, "mapping snapshot/structure ready");
        }

        private static DataGridViewRow Select(DataGridView grid, int column, string value)
        {
            var row = grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => Equals(r.Cells[column].Value, value))
                ?? throw new InvalidOperationException($"Missing row {value} in {grid.Name}");
            SelectRow(grid, row.Index);
            if (!row.Displayed) grid.FirstDisplayedScrollingRowIndex = row.Index;
            return row;
        }

        private static void Choose(ComboBox combo, string text)
        {
            var index = Enumerable.Range(0, combo.Items.Count).FirstOrDefault(n =>
                combo.Items[n]?.ToString()?.StartsWith(text, StringComparison.Ordinal) == true, -1);
            Check(index >= 0, "choice " + text);
            combo.SelectedIndex = index;
        }

        private static TreeNode Reveal(Form editor, string query)
        {
            Find<TextBox>(editor, "MappingSourceSearch").Text = query;
            var matches = Find<ComboBox>(editor, "MappingStructureMatches");
            matches.SelectedIndex = 1;
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(matches, [EventArgs.Empty]);
            return Find<TreeView>(editor, "MappingSourceTree").SelectedNode!;
        }

        private static void Drop(TreeNode source, DataGridViewRow row, DataGridView target)
        {
            DropNode(source.Tag!,target,Position(row,target));
        }

        private static Point Position(DataGridViewRow row,DataGridView target)
        {
            var rect=target.GetCellDisplayRectangle(1,row.Index,false);
            return new(rect.X+rect.Width/2,rect.Y+rect.Height/2);
        }

        private static void Drop(TreeNode source, Control target, Point position) =>DropNode(source.Tag!,target,position);

        private static void DropNode(object source, Control target, Point position)
        {
            var point = target.PointToScreen(position);
            var args = new DragEventArgs(new DataObject(source), 0, point.X, point.Y, DragDropEffects.Copy, DragDropEffects.None);
            typeof(Control).GetMethod("OnDragOver", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [args]);
            Check(args.Effect == DragDropEffects.Copy, "drag feedback accepts target");
            typeof(Control).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [args]);
        }

        private static Task DriveModal(Control parent, string button, string name, Func<Form, Task> action) =>
            DriveModal(() => Click(parent, button), name, action);

        private static async Task DriveModal(Action show, string name, Func<Form, Task> action)
        {
            Form? dialog = null;
            var before = Application.OpenForms.Cast<Form>().ToHashSet();
            var drive = Drive();
            show();
            await drive;
            async Task Drive()
            {
                try
                {
                    await Until(() => (dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Name == name && f.Visible && !before.Contains(f))) != null, name);
                    await action(dialog!);
                    await Until(() => dialog!.IsDisposed || !dialog.Visible, "closed " + name);
                }
                catch
                {
                    if (dialog is { IsDisposed: false })
                    {
                        // Keep failures diagnosable even if closing an editor with a modified draft.
                        var close = Answer("Zavřít editor", 6, optional: true);
                        dialog.Close();
                        await close;
                    }
                    throw;
                }
            }
        }

        private static async Task Answer(string title, int buttonId, bool optional = false)
        {
            nint window = 0;
            nint button = 0;
            try
            {
                await Until(() =>
                {
                    window = FindWindow("#32770", title);
                    return window != 0 && GetWindowThreadProcessId(window, out uint owner) != 0 && owner == Environment.ProcessId &&
                        (button = GetDlgItem(window, buttonId)) != 0;
                }, "confirmation " + title);
                Check(PostMessage(window, 0x111, (nuint)buttonId, button), "answer " + title);
                await Until(() => !IsWindow(window), "close confirmation " + title);
            }
            catch (TimeoutException) when (optional) { }
        }

        private async Task Capture(Form window, string name)
        {
            window.Refresh();
            await Task.Delay(120);
            string directory = Path.Combine(output, "screenshots");
            Directory.CreateDirectory(directory);
            using var bitmap = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
            using var graphics = Graphics.FromImage(bitmap);
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(window.Handle, dc, 3), "print published window " + name); }
            finally { graphics.ReleaseHdc(dc); }
            string fileName = name + ".png";
            bitmap.Save(Path.Combine(directory, fileName), ImageFormat.Png);
            Images.Add(fileName);
        }

        /// <summary>Otevře kontextovou nabídku tabulky u aktuální buňky a uloží snímek okna i s nabídkou.</summary>
        private async Task CaptureMenu(Form window, DataGridView grid, string name)
        {
            var menu = grid.ContextMenuStrip!;
            var cell = grid.CurrentCell is { } current ? grid.GetCellDisplayRectangle(current.ColumnIndex, current.RowIndex, false) : Rectangle.Empty;
            menu.Show(grid, new Point(cell.Left + 24, cell.Bottom - 4));
            try
            {
                window.Refresh();
                await Task.Delay(180);
                string directory = Path.Combine(output, "screenshots");
                Directory.CreateDirectory(directory);
                using var bitmap = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    nint dc = graphics.GetHdc();
                    try { Check(PrintWindow(window.Handle, dc, 3), "print window under menu " + name); }
                    finally { graphics.ReleaseHdc(dc); }
                }
                using var popup = new Bitmap(menu.Width, menu.Height);
                using (var graphics = Graphics.FromImage(popup))
                {
                    nint dc = graphics.GetHdc();
                    try { Check(PrintWindow(menu.Handle, dc, 2), "print context menu " + name); }
                    finally { graphics.ReleaseHdc(dc); }
                }
                using (var graphics = Graphics.FromImage(bitmap))
                    graphics.DrawImage(popup, window.PointToClient(menu.Bounds.Location));
                string fileName = name + ".png";
                bitmap.Save(Path.Combine(directory, fileName), ImageFormat.Png);
                Images.Add(fileName);
            }
            finally { menu.Close(); }
        }
    }
}
