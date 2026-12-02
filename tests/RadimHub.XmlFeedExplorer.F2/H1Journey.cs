using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static void ActivateLink(LinkLabel link) => typeof(LinkLabel).GetMethod("OnLinkClicked", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(link, [new LinkLabelLinkClickedEventArgs(link.Links[0])]);

    private static async void BeginH1(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle -= BeginH1;
        string directory = Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_H1")!);
        try
        {
            var journey = new MappingJourney(app, directory);
            await journey.VerifyH1(app);
            File.WriteAllText(Path.Combine(directory, "result.json"), JsonSerializer.Serialize(new
            {
                Build = typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Tests = journey.Passed, Images = journey.DpiImages
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(directory, "failed.txt"), error.ToString());
            Environment.ExitCode = 1;
        }
        finally { if (!app.IsDisposed) app.Close(); }
    }

    private sealed partial class MappingJourney
    {
        internal async Task VerifyH1(MainForm app)
        {
            await OpenShell();
            app.ClientSize = new(1440, 900);
            var catalog = _scheduler.Catalog;
            var missing = new Feed(Guid.NewGuid(), "Nedostupný ukázkový zdroj",
                [new(Guid.NewGuid(), SourceKind.File, Path.Combine(_root, "missing.xml"))], []);
            var secondPath = Path.Combine(_root, "alternative.xml");
            await File.WriteAllTextAsync(secondPath, "<other><sample/></other>");
            var second = new Source(Guid.NewGuid(), SourceKind.File, secondPath);
            catalog.ConfigureFeed(missing, new(new(IndexMode.Structural), Retries: 0), null);
            var primary = catalog.Load(_feed).Definition;
            catalog.ConfigureFeed(primary with { Sources = [primary.Sources[0], second] }, new(new(IndexMode.Structural)), catalog.Load(_feed).Revision);
            await _scheduler.Enqueue(new([missing.Id]), UpdateOperation.Check).Single().Completion;
            Click(_screen, "NavigateOverview");
            await Until(() => Descendants(_screen).OfType<LinkLabel>().Any(l => l.Visible &&
                l.AccessibleName?.Contains(missing.Name, StringComparison.Ordinal) == true), "dashboard issue linked");
            var issue = Descendants(_screen).OfType<LinkLabel>().Single(l => l.Visible && l.AccessibleName?.Contains(missing.Name, StringComparison.Ordinal) == true);
            await CapturePolish(app, "01-prehled");
            app.SetTheme(HubTheme.Dark);
            await CapturePolish(app, "01-prehled-tmavy");
            app.SetTheme(HubTheme.Light);
            await DriveModal(() => ActivateLink(issue), "FeedDetails", form =>
            {
                Check(form.Text.Contains(missing.Name, StringComparison.Ordinal) && Find<TabControl>(form, "FeedDetailTabs").SelectedTab?.Text == "Historie",
                    "dashboard opens exact issue history");
                Click(form, "CloseFeedDetail");
                return Task.CompletedTask;
            });
            var library = Grid(_screen, "FeedLibraryGrid");
            await Until(() => HasRow(library, 1, primary.Name), "library ready");
            var row = Select(library, 1, primary.Name);
            Check(Equals(row.Cells["source"].Value, Path.GetFileName(primary.Sources[0].Location)), "short file name");
            await DriveModal(_screen, "OpenFeedDetail", "FeedDetails", async form =>
            {
                SelectTab(form, "FeedDetailTabs", "Zdroje");
                var sources = Grid(form, "FeedDetailSources");
                Select(sources, 2, Path.GetFileName(secondPath));
                await DriveModal(form, "CompareSavedSource", "SourceComparison", async comparison =>
                {
                    Click(comparison, "RunSourceComparison");
                    var result = Find<TextBox>(comparison, "SourceComparisonResult");
                    await Until(() => result.Text.StartsWith("Zjištěny strukturální rozdíly", StringComparison.Ordinal), "read-only alternate structure");
                    Click(comparison, "CloseSourceComparison");
                });
                Click(form, "DetailSourceUp");
                await Until(() => Grid(form, "FeedDetailSources").Visible &&
                    Equals(Grid(form, "FeedDetailSources").Rows[0].Cells[2].Value, "alternative.xml"), "new priority is visible on the same tab");
                Check(catalog.Load(_feed).Definition.Sources[0].Id != second.Id, "changes are staged before saving");
                Click(form, "SaveFeedChanges");
                await Until(() => catalog.Load(_feed).Definition.Sources[0].Id == second.Id &&
                    Find<Button>(form,"CloseFeedDetail").Enabled, "priority saved from the detail");
                await CapturePolish(form, "02-zdroje-a-priority");
                Click(form, "CloseFeedDetail");
            });
            app.SetTheme(HubTheme.Dark);
            await Until(() => Find<Button>(_screen, "OpenFeedDetail").Enabled, "feed detail ready after saving");
            await DriveModal(_screen, "OpenFeedDetail", "FeedDetails", async form =>
            {
                SelectTab(form, "FeedDetailTabs", "Zdroje");
                await CapturePolish(form, "02-zdroje-a-priority-tmavy");
                Click(form, "CloseFeedDetail");
            });
            app.SetTheme(HubTheme.Light);
            Check(catalog.Load(_feed).Definition.Sources[0].Id == second.Id, "source identity retained");
            Check((await _scheduler.Enqueue(new([_feed]), UpdateOperation.Fetch).Single().Completion).Source == second.Id, "subsequent acquisition uses the new priority");
            Passed.Add("Contextual issue link, compact source address, alternative preview and saved priority used by the scheduler");

            Click(_screen, "NavigateViewer");
            var viewer = Field<Control>(_screen, "_viewer");
            string local = Path.Combine(_root, "registrace.xml");
            await File.WriteAllTextAsync(local, "<shop><row>První</row><row>Druhý</row></shop>");
            OpenFile(local);
            await Until(() => Find<Button>(viewer, "ViewerRegisterSource").Visible && Field<ViewerDocument?>(viewer,"_current")?.SourceLimited == false,
                "opened local XML can be registered");
            SelectTab(viewer, "ViewerTabs", "XML");
            Find<ComboBox>(viewer, "ViewerXmlMode").SelectedIndex = 1;
            Check(Find<RichTextBox>(viewer,"ViewerXmlText").Text.Contains("</shop>", StringComparison.Ordinal), "complete small original XML");
            await Register("Ukázkové lokální XML", true, "registrace.xml");
            await Until(() => catalog.ReadLibrary().Feeds.Any(f => f.Name == "Ukázkové lokální XML" && f.Snapshot != null),
                "explicit first acquisition succeeded");

            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var source = new Source(Guid.NewGuid(), SourceKind.Http, $"http://127.0.0.1:{port}/fixture.xml", TrustNetwork: true, PublicHttp: true);
                var response = Task.Run(async () =>
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(16));
                    using var client = await listener.AcceptTcpClientAsync(timeout.Token);
                    using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                    while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 }) { }
                    await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Length: 9\r\nConnection: close\r\n\r\n<sample/>"u8.ToArray(), timeout.Token);
                });
                var approval = Answer("Schválení zdroje", 1);
                viewer.GetType().GetMethod("OpenSource", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(viewer, [source, null]);
                await approval;
                await Until(() => Find<Button>(viewer, "ViewerRegisterSource").Visible, "opened remote URL can be registered");
                await response;
                await Register("Ukázkové chráněné URL", false, "127.0.0.1");
                await Until(() => catalog.ReadLibrary().Feeds.Any(f => f.Name == "Ukázkové chráněné URL" &&
                    f.Snapshot == null && f.Sources.Single().ApprovalRequired), "registration keeps HTTP approval and postpones acquisition");
            }

            Click(_screen, "NavigateLibrary");
            await Until(() => library.Rows.Cast<DataGridViewRow>().Any(r => Equals(r.Cells[1].Value, "Ukázkové chráněné URL") &&
                Equals(r.Cells[0].Value, "Čeká na první stažení")), "postponed state visible");
            await CapturePolish(app, "05a-knihovna");
            app.SetTheme(HubTheme.Dark);
            await CapturePolish(app, "05b-knihovna-tmava");
            app.SetTheme(HubTheme.Light);
            Select(library, 1, "Ukázkové chráněné URL");
            await DriveModal(_screen, "OpenFeedDetail", "FeedDetails", async form =>
            {
                SelectTab(form, "FeedDetailTabs", "Zdroje");
                Select(Grid(form, "FeedDetailSources"), 2, "127.0.0.1");
                var confirmation = Answer("Schválení zdroje", 1);
                Click(form, "ApproveSource");
                await confirmation;
                await Until(() => Equals(Grid(form, "FeedDetailSources").Rows[0].Cells[3].Value, "Připraven"), "stored protected source explicitly approved");
                Click(form, "CloseFeedDetail");
            });
            await Until(() => Find<Button>(_screen, "AddFeed").Enabled, "ready to register a new feed");
            await DriveModal(_screen, "AddFeed", "RegisterFeed", async editor =>
            {
                Find<TextBox>(editor,"FeedName").Text = "Ukázkové HTTPS";
                SelectTab(editor, "FeedEditorTabs", "Zdroje");
                await DriveModal(editor, "AddSource", "SourceEditor", async source =>
                {
                    var path = Find<TextBox>(source, "SourceLocation");
                    var paste = Field<Func<string, bool>>(path, "SplitPaste");
                    var decision = Answer("Rozdělit HTTPS adresu", 6);
                    const string query = "same=%61&same=%2f&space=a+b";
                    Check(paste("https://public.invalid/feed?" + query), "full URL handled by the protected paste path");
                    await decision;
                    var secret = Find<TextBox>(source, "SourceQuery");
                    Check(path.Text == "https://public.invalid/feed" && secret.Text == query && secret.UseSystemPasswordChar, "raw query safely masked and separate");
                    var tabs = Descendants(source).OfType<TabControl>().Single();
                    tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(tab => tab.Text == "Citlivé údaje");
                    await CapturePolish(source, "06-chranena-query");
                    Click(source, "SaveSource");
                });
                await CapturePolish(editor, "05-registrace-s-chranenym-zdrojem");
                var postpone = Answer("První stažení", 7);
                Click(editor, "SaveFeed");
                await postpone;
            });
            await Until(() => catalog.ReadLibrary().Feeds.Any(f => f.Name == "Ukázkové HTTPS"), "reviewed HTTPS saved");
            var https = catalog.ReadLibrary().Feeds.Single(f => f.Name == "Ukázkové HTTPS").Sources.Single();
            Check(https is { ApprovalRequired: false, PrivateQuery: true, SecretId: not null } &&
                !catalog.Export().Contains("same=%61", StringComparison.Ordinal), "public HTTPS and encrypted query");
            string broken = Path.Combine(_root, "neplatny.xml");
            await File.WriteAllTextAsync(broken, "<invalid>");
            await Until(() => Find<Button>(_screen, "AddFeed").Enabled, "ready to register malformed XML");
            await DriveModal(_screen, "AddFeed", "RegisterFeed", async editor =>
            {
                Find<TextBox>(editor,"FeedName").Text = "Ukázkové neplatné XML";
                SelectTab(editor, "FeedEditorTabs", "Zdroje");
                await DriveModal(editor, "AddSource", "SourceEditor", source =>
                {
                    Find<TextBox>(source, "SourceLocation").Text = broken;
                    Click(source, "SaveSource");
                    return Task.CompletedTask;
                });
                SelectTab(editor, "FeedEditorTabs", "Aktualizace");
                Find<NumericUpDown>(editor, "UpdateRetries").Value = 0;
                var download = Answer("První stažení", 6);
                Click(editor, "SaveFeed");
                await download;
            });
            await Until(() => catalog.ReadLibrary().Feeds.Any(f => f.Name == "Ukázkové neplatné XML" && f.Snapshot == null && f.State == UpdateState.Failed),
                "malformed first XML rejected without a snapshot");
            Passed.Add("Local XML and loopback URL registration, explicit approval, first acquisition, postponement and validation failure, secure HTTPS split handler and catalog redaction");

            string big = Path.Combine(_root, "strom.xml");
            string marker = "<t:leaf code='A'>Ukázka hodnoty</t:leaf>";
            string branches = "<branches>" + string.Concat(Enumerable.Range(0, 1500).Select(i => $"<p{i}>a</p{i}>")) + "</branches>";
            string records = string.Concat(Enumerable.Range(1, 110).Select(i => $"<row id='{i}'>{marker}<body>{new string('x', 3200)}</body></row>"));
            await File.WriteAllTextAsync(big, $"<feed xmlns:t='urn:h1:test'>{records}{branches}</feed>");
            Click(_screen,"NavigateViewer");
            OpenFile(big);
            await Until(() => Field<ViewerDocument?>(viewer, "_current")?.Structure.Count > 1500 &&
                Find<ComboBox>(viewer, "ViewerRecordPath").Items.Count > 0, "wide viewer profile available");
            var paths = Find<ComboBox>(viewer,"ViewerRecordPath");
            Choose(paths, "/feed/row");
            var tree = Find<TreeView>(viewer,"ViewerStructure");
            var root = tree.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "feed" });
            root.Expand();
            var wide = root.Nodes.Cast<TreeNode>().Single(n => n.Tag is PathStatistics { Path.LocalName: "branches" });
            wide.Expand();
            Check(wide.Nodes.Count <= 129 && wide.Nodes[^1].Tag?.GetType().Name == "MoreNodes", "large branch uses bounded child pages");
            Find<TextBox>(viewer,"ViewerStructureSearch").Text = "p1499";
            var matches = Find<ComboBox>(viewer,"ViewerStructureMatches");
            matches.SelectedIndex = 1;
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(matches,[EventArgs.Empty]);
            Check(tree.SelectedNode?.Tag is PathStatistics { Path.LocalName: "p1499" } && wide.Nodes.Count <= 130, "search can reveal a deep child without expanding all siblings");
            await Until(() => Find<TextBox>(viewer,"ViewerStructureSample").Text == "a", "sample is first occurrence");
            Find<CheckBox>(viewer,"ViewerHideText").Checked = true;
            Check(!tree.Nodes.Cast<TreeNode>().SelectMany(n => n.Nodes.Cast<TreeNode>()).Any(n => n.Tag is PathStatistics { Path.Kind: NodeKind.Text }),
                "helper text nodes can be hidden");
            Click(viewer,"ViewerCollapseTree");
            Check(!root.IsExpanded || root.TreeView == null,"collapse all");
            Find<CheckBox>(viewer,"ViewerHideText").Checked = false;
            Find<TextBox>(viewer,"ViewerStructureSearch").Text = "leaf";
            matches.SelectedIndex = 1;
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(matches,[EventArgs.Empty]);
            Check(tree.SelectedNode?.Tag is PathStatistics { Path.Kind: NodeKind.Element, Path.LocalName: "leaf" }, "namespace-aware search");
            Click(viewer,"ViewerExpandBranch");
            var children = tree.SelectedNode!.Nodes.Cast<TreeNode>().Select(node => (node.Tag as PathStatistics)?.Path.Kind).ToArray();
            Check(children.Contains(NodeKind.Attribute) && children.Contains(NodeKind.Text), "attribute and helper text nodes are accessible");
            await Until(() => Find<TextBox>(viewer,"ViewerStructureSample").Text == "Ukázka hodnoty", "namespaced element sample");

            Find<TextBox>(viewer,"ViewerStructureSearch").Text = "branches";
            matches.SelectedIndex = 1;
            typeof(ComboBox).GetMethod("OnSelectionChangeCommitted",BindingFlags.Instance|BindingFlags.NonPublic)!
                .Invoke(matches,[EventArgs.Empty]);
            Check(tree.SelectedNode?.Tag is PathStatistics {Path.LocalName:"branches"},"document branch outside records");
            tree.ContextMenuStrip!.Items.Cast<ToolStripItem>().Single(i=>i.Text=="Prozkoumat výskyty této větve").PerformClick();
            await Until(()=>Find<Label>(viewer,"ViewerSampleStatus").Text.Contains("Omezená ukázka",StringComparison.Ordinal) &&
                tree.Nodes.Count==1 && tree.Nodes[0].Nodes.Count is >0 and <512,"bounded real branch occurrence");
            Choose(Find<ComboBox>(viewer,"ViewerTreeMode"),"Struktura");

            SelectTab(viewer,"ViewerTabs","XML");
            Find<ComboBox>(viewer,"ViewerXmlMode").SelectedIndex = 0;
            var count = Find<ComboBox>(viewer,"ViewerXmlCount");
            var xml = Find<RichTextBox>(viewer,"ViewerXmlText");
            count.SelectedItem = 5;
            await Until(() => xml.Text.Contains("Záznam 5", StringComparison.Ordinal) && Find<Button>(viewer,"ViewerXmlNext").Enabled,"five records rendered");
            Click(viewer,"ViewerXmlNext");
            await Until(() => xml.Text.Contains("Záznam 6", StringComparison.Ordinal) && xml.Text.Contains("Záznam 10", StringComparison.Ordinal) &&
                Find<Button>(viewer,"ViewerXmlPrevious").Enabled, "next five records");
            Click(viewer,"ViewerXmlPrevious");
            await Until(() => xml.Text.Contains("Záznam 1 ",StringComparison.Ordinal) && Find<Button>(viewer,"ViewerXmlNext").Enabled,"previous records");
            count.SelectedItem = 100;
            Click(viewer, "ViewerCancel");
            await Until(() => Find<Label>(viewer,"ViewerXmlSummary").Text.Contains("přerušeno",StringComparison.Ordinal),"XML reading canceled");
            count.SelectedItem = 50;
            await Until(() => xml.Text.Length > 0 && Find<Button>(viewer,"ViewerXmlNext").Enabled,"new window after cancel");
            count.SelectedItem = 100;
            await Until(() => Find<Label>(viewer,"ViewerXmlSummary").Text.Contains("limit textu",StringComparison.Ordinal),"bounded rendered page");
            string copy = (string)Field<Control>(viewer,"_xml").GetType().GetProperty("CopyText")!.GetValue(Field<Control>(viewer,"_xml"))!;
            Check(copy.StartsWith("<!-- Rekonstruované záznamy",StringComparison.Ordinal) && xml.Text.Length <= 256 * 1024,"bounded copy retains reconstruction mark");
            await CapturePolish(app, "03-xml-a-strom");
            app.SetTheme(HubTheme.Dark);
            app.ClientSize = new(1200, 805);
            await CapturePolish(app, "04-xml-a-strom-tmavy");
            Click(viewer, "ViewerCloseDocument");
            await Until(() => Field<ViewerDocument?>(viewer,"_current") == null && !Find<Button>(viewer,"ViewerCancel").Enabled, "viewer resources released");
            Passed.Add("Original XML, bounded reconstruction, forward/back navigation, cancellation, copy text, bounded structure, search, sample and both themes");
            var editSplit = viewer.GetType().Assembly.GetType("RadimHub.Modules.XmlFeedExplorer.UnitBindingPane")!
                .GetMethod("EditSplit", BindingFlags.Static | BindingFlags.NonPublic)!;
            object? splitChoice = null;
            await DriveModal(() => splitChoice = editSplit.Invoke(null, [viewer, null, true]), "UnitDimensionsDialog", async dialog =>
            {
                Find<CheckBox>(dialog, "UnitSplitEnabled").Checked = true;
                Choose(Find<ComboBox>(dialog,"UnitDimensionSeparator"), "Vlastní…");
                Click(dialog, "UnitDimensionApply");
                Check(dialog.Visible, "empty custom delimiter is rejected");
                Find<TextBox>(dialog, "UnitCustomSeparator").Text = " - ";
                Check(!Descendants(dialog).OfType<Label>().Any(label => label.Text.StartsWith("Zadejte doslovný", StringComparison.Ordinal)),
                    "editing clears the previous validation message");
                await CapturePolish(dialog, "07-vlastni-oddelovac");
                Click(dialog, "UnitDimensionApply");
            });
            Check(splitChoice?.GetType().GetProperty("Value")?.GetValue(splitChoice) is DimensionSplit { Separator: " - " },
                "custom separator keeps significant whitespace");
            Passed.Add("Dimension editor rejects an empty literal and preserves spaces in a custom delimiter");
            await _module.ShutdownAsync(CancellationToken.None);

            void OpenFile(string path) => viewer.GetType().GetMethod("OpenFile", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(viewer, [path]);

            async Task Register(string name, bool now, string expectedSource)
            {
                await DriveModal(viewer,"ViewerRegisterSource","RegisterFeed",async editor =>
                {
                    SelectTab(editor,"FeedEditorTabs","Zdroje");
                    Check(Equals(Grid(editor,"EditSources").Rows[0].Cells[2].Value, expectedSource), "source pre-filled");
                    Find<TextBox>(editor,"FeedName").Text = name;
                    var follow = Answer("První stažení", now ? 6 : 7);
                    Click(editor,"SaveFeed");
                    await follow;
                });
            }
        }
    }
}
