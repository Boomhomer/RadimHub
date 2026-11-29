using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginViewer(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell) return;
        Application.Idle -= BeginViewer;
        Control.CheckForIllegalCrossThreadCalls = true;
        string? hardening = Environment.GetEnvironmentVariable("RADIMHUB_F31_EVIDENCE");
        bool verifyHardening = !string.IsNullOrWhiteSpace(hardening);
        var output = Path.GetFullPath((verifyHardening ? hardening : Environment.GetEnvironmentVariable("RADIMHUB_F3_EVIDENCE"))!);
        Directory.CreateDirectory(output);
        try
        {
            var run = new ViewerJourney(shell, output);
            if (verifyHardening) await run.VerifyHardening();
            else await run.Verify();
            File.WriteAllText(Path.Combine(output, "result.json"), JsonSerializer.Serialize(new
            {
                Process = Environment.ProcessPath,
                Build = typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                shell.DeviceDpi,
                Tests = run.Passed, Images = run.Images, Large = run.Measurement
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failed.txt"), error.ToString());
            Environment.ExitCode = 1;
        }
        finally { shell.Close(); }
    }

    private sealed partial class ViewerJourney(MainForm shell, string output)
    {
        private readonly string _root = Path.Combine(output, "session-" + Guid.NewGuid().ToString("N"));
        private const string Id = "XmlFeedExplorer";
        private string _fixture = "", _moduleRoot = "";
        private IModule _module = null!;
        private Control _viewer = null!;
        private UpdateScheduler _scheduler = null!;
        public List<string> Passed { get; } = [];
        public List<string> Images { get; } = [];
        public object? Measurement { get; private set; }

        public async Task Verify()
        {
            await OpenShell();
            await ViewerLayoutAndData();
            await Adapters();
            await Snapshots();
            await ReplacementAndErrors();
            if (Environment.GetEnvironmentVariable("RADIMHUB_F3_LARGE") is { Length: > 0 } large)
                await Measure(large);
            await Shutdown();
        }

        private async Task OpenShell()
        {
            Directory.CreateDirectory(_root);
            _fixture = Path.Combine(_root, "ukazkovy-katalog.xml");
            await File.WriteAllTextAsync(_fixture, Fixture(), new UTF8Encoding(false));
            var paths = new HubPaths(_root);
            _moduleRoot = paths.ModuleDirectory(Id);
            var host = Field<ModuleHost>(shell, "_host");
            SetField(host, "_paths", paths);
            var settings = new ShellSettingsStore(paths.ShellDirectory);
            settings.Load();
            SetField(shell, "_settingsStore", settings);
            shell.WindowState = FormWindowState.Normal;
            shell.Location = new(35, 35);
            shell.ClientSize = new(1280, 800);
            shell.SetTheme(HubTheme.Light);
            shell.OpenModule(Id);
            _module = Field<Dictionary<string, IModule>>(host, "_modules")[Id];
            await Until(() => (_scheduler = Field<UpdateScheduler>(_module.Screen, "_scheduler")) is not null, "viewer scheduler ready");
            Click(_module.Screen, "NavigateViewer");
            _viewer = Descendants(_module.Screen).Single(control => control.GetType().Name == "ViewerSection");
        }

        private async Task ViewerLayoutAndData()
        {
            Drop(_fixture);
            var document = await Ready();
            Check(_scheduler.Catalog.ReadFeedNames().Count == 0, "ad-hoc opening did not register a feed");
            Check(document.Structure.Any(item => item.Path.Kind == NodeKind.Namespace) &&
                document.Structure.Any(item => item.Path.LocalName == "em" && item.Path.NamespaceUri == "urn:sample:metadata"), "namespace stats");
            var grid = Grid(_viewer, "ViewerTable");
            await Until(() => grid.RowCount == 25, "first page");
            Check(grid.Columns.Cast<DataGridViewColumn>().Any(column => column.HeaderText == "kod"), "record candidate selected");
            int codes = grid.Columns.Cast<DataGridViewColumn>().Single(column => column.HeaderText == "kod").Index;
            Check(Equals(grid.Rows[0].Cells[codes].Value, "000001") && grid.Rows.Count == ViewerDocument.PageSize, "bounded raw values");
            int names = grid.Columns.Cast<DataGridViewColumn>().Single(column => column.HeaderText == "nazev").Index;
            int groups = grid.Columns.Cast<DataGridViewColumn>().Single(column => column.HeaderText == "skupina").Index;
            int variants = grid.Columns.Cast<DataGridViewColumn>().Single(column => column.HeaderText == "varianty/varianta").Index;
            Check(Equals(grid[groups, 1].Value, "—") && Equals(grid[variants, 0].Value, "Základ  [2×]"),
                "missing fields and repeated nested values");
            IDataObject? clipboard = Clipboard.GetDataObject();
            try
            {
                grid.ClearSelection();
                grid[codes, 0].Selected = grid[names, 0].Selected = true;
                grid.ContextMenuStrip!.Items[0].PerformClick();
                Check(Clipboard.GetText() == "\"000001\"\t\"  Ukázková položka 01  \"", "worksheet copy preserves text");
            }
            finally
            {
                if (clipboard is null) Clipboard.Clear();
                else Clipboard.SetDataObject(clipboard, copy: true);
            }
            grid.ClearSelection();
            var tree = Find<TreeView>(_viewer, "ViewerStructure");
            var root = tree.Nodes.Cast<TreeNode>().Single(node => node.Tag is PathStatistics { Path.Kind: NodeKind.Element });
            var row = root.Nodes.Cast<TreeNode>().Single(node => node.Tag is PathStatistics { Path.LocalName: "polozka" });
            Check(row.Nodes.Count == 1 && row.Nodes[0].Tag is null, "structure is lazy");
            row.Expand();
            Check(row.Nodes.Cast<TreeNode>().Any(node => node.Tag is PathStatistics { Path.Kind: NodeKind.Attribute }), "attribute paths visible");
            tree.SelectedNode = row;
            await Capture("01-strom-tabulka-light");
            shell.SetTheme(HubTheme.Dark);
            await Capture("02-strom-tabulka-dark");
            var split = Find<SplitContainer>(_viewer, "ViewerSplit");
            split.SplitterDistance += 34;
            Click(_viewer, "ViewerToggleTree");
            Check(split.Panel1Collapsed, "tree toggle closes pane");
            Click(_viewer, "ViewerToggleTree");
            Check(!split.Panel1Collapsed, "tree toggle restores pane");
            shell.ClientSize = new(840, 560);
            await Task.Delay(80);
            Check(grid.Width > 250, "readable work area at minimum shell size");
            shell.ClientSize = new(1280, 800);

            Click(_viewer, "ViewerLast");
            await Until(() => Ordinal() == "64" && grid.RowCount == 14, "last record and page");
            Click(_viewer, "ViewerFirst");
            await Until(() => Ordinal() == "1" && grid.RowCount == 25, "first record");
            Find<TextBox>(_viewer, "ViewerOrdinal").Text = "35";
            Click(_viewer, "ViewerJump");
            await Until(() => Ordinal() == "35" && Equals(grid[0, 0].Value, 26L), "seek to known ordinal");
            Click(_viewer, "ViewerFirst");
            await Until(() => Ordinal() == "1", "return to initial record");
            var attributes = document.Structure.Single(item => item.Path.LocalName == "kod" && item.Path.Kind == NodeKind.Element);
            var found = document.ReadPage(attributes.Path.Canonical, 1, 1).Single();
            Check(found.Values.Any(value => value.Text == "000001"), "standalone node preview");
            var price = root.Nodes.Cast<TreeNode>().Single(node => node.Tag is PathStatistics { Path.LocalName: "poznamka" });
            tree.SelectedNode = price;
            tree.ContextMenuStrip!.Items[0].PerformClick();
            await Until(() => grid.RowCount == 1, "manual singleton selection");
            tree.SelectedNode = row;
            tree.ContextMenuStrip.Items[0].PerformClick();
            await Until(() => grid.RowCount == 25, "restore record path from structure");
            Check(!document.ReadPage(((PathStatistics)row.Tag!).Path.Canonical, 1, 1).Single().Limited &&
                document.ReadPage(((PathStatistics)row.Tag!).Path.Canonical, 64, 1).Single().Limited, "precise truncation status");

            Tabs().SelectedIndex = 1;
            var detail = Find<TreeView>(_viewer, "ViewerDetail");
            var valueNode = detail.Nodes.Cast<TreeNode>().SelectMany(TreeNodes)
                .Single(node => node.Tag is ViewerValue { Text: "  Ukázková položka 01  " });
            detail.SelectedNode = valueNode;
            Check(Find<TextBox>(_viewer, "ViewerDetailValue").Text == "  Ukázková položka 01  ", "detail preserves whitespace");
            await Capture("03-vnoreny-detail");
            Tabs().SelectedIndex = 2;
            var xml = Find<RichTextBox>(_viewer, "ViewerXmlText");
            Check(xml.Text.Contains("000001") && xml.Text.StartsWith("<polozka", StringComparison.Ordinal), "reconstructed fragment");
            await Capture("04-xml-nahled");
            Find<ComboBox>(_viewer, "ViewerXmlMode").SelectedIndex = 1;
            Check(xml.Text.StartsWith("<?xml", StringComparison.Ordinal), "original prefix separate from reconstruction");
            Tabs().SelectedIndex = 3;
            Check(Find<TextBox>(_viewer, "ViewerStatistics").Text.Contains("urn:sample:metadata"), "statistics include namespace");
            await Capture("05-statistiky");
            Passed.Add("Ad-hoc drop, namespace-aware lazy tree, candidate and manual path, bounded paging, details, XML, splitter and themes");
        }

        private async Task Adapters()
        {
            var viewer = _scheduler.CreateViewer();
            const string shortXml = "<data><row key=\"012\"/><row key=\"014\"/></data>";
            string zipName = Path.Combine(_root, "fixture.zip");
            using (var zip = ZipFile.Open(zipName, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(zip.CreateEntry("data.xml").Open()))
                writer.Write(shortXml);
            Tabs().SelectedIndex = 0;
            Drop(zipName);
            var zipDoc = await Ready();
            Check(zipDoc.SourcePrefix == shortXml, "ZIP opened through the viewer");

            string gzipName = Path.Combine(_root, "fixture.gz");
            await using (var output = File.Create(gzipName))
            await using (var gzip = new GZipStream(output, CompressionMode.Compress))
                await gzip.WriteAsync(Encoding.UTF8.GetBytes(shortXml));
            using (var gzip = await viewer.OpenSourceAsync(new(Guid.NewGuid(), SourceKind.File, gzipName, ArchiveKind.Gzip), false))
                Check(gzip.SourcePrefix == shortXml, "GZIP adapter");

            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var http = new Source(Guid.NewGuid(), SourceKind.Http, $"http://127.0.0.1:{port}/fixture.xml",
                    TrustNetwork: true, PublicHttp: true);
                await RequireCode(() => viewer.OpenSourceAsync(http, false), "ApprovalRequired");
                await RequireCode(() => viewer.OpenSourceAsync(new(Guid.NewGuid(), SourceKind.File, @"\\localhost\fixture\sample.xml"), false), "ApprovalRequired");
                var response = Task.Run(async () =>
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                    using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
                    await using var stream = connection.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
                    while (await reader.ReadLineAsync(timeout.Token) is { Length: > 0 }) { }
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {shortXml.Length}\r\nConnection: close\r\n\r\n{shortXml}"), timeout.Token);
                });
                using var remote = await viewer.OpenSourceAsync(http, true);
                Check(remote.SourcePrefix == shortXml, "approved HTTP adapter");
                await response;
            }
            finally { listener.Stop(); }

            string legacy = Path.Combine(_root, "legacy.xml");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            await File.WriteAllTextAsync(legacy, "<?xml version=\"1.0\" encoding=\"windows-1250\"?><a><b>Žluťoučký</b></a>",
                Encoding.GetEncoding(1250));
            using (var document = await viewer.OpenSourceAsync(new(Guid.NewGuid(), SourceKind.File, legacy), false))
                Check(document.Encoding == "windows-1250" && document.SourcePrefix.Contains("Žluťoučký"), "legacy code page");
            Passed.Add("ZIP, GZIP, approved loopback URL, UNC approval gate and Windows-1250");
        }

        private async Task Snapshots()
        {
            string input = Path.Combine(_root, "snapshot-fixture.xml");
            var catalog = _scheduler.Catalog;
            var feed = new Feed(Guid.NewGuid(), "Ukázka snapshotů", [new(Guid.NewGuid(), SourceKind.File, input)], []);
            const string older = "<history><record>older</record><record>first</record></history>";
            string newer = "<history><record>newer</record><record>" + new string('x', 75_000) + "</record></history>";
            var acquirer = new FeedAcquirer(catalog, new(Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe")));
            await File.WriteAllTextAsync(input, older);
            catalog.ConfigureFeed(feed, new(new(IndexMode.Structural), Retention: new(CacheBytes: 65536)), null);
            var first = await acquirer.AcquireAsync(feed.Id);
            await PickSnapshot(0);
            Check((await Ready()).Profile.Hash == first.Hash, "latest snapshot chosen");
            await File.WriteAllTextAsync(input, newer);
            var second = await acquirer.AcquireAsync(feed.Id);
            Check(Current()!.Profile.Hash == first.Hash && Current()!.SourcePrefix == older && second.Hash != first.Hash,
                "incoming snapshot does not replace open document");
            var locked = await _scheduler.MaintainFeedAsync(feed.Id);
            Check(locked.Snapshots == 0 && catalog.ViewerSnapshots(feed.Id, 0, 4).Count == 2, "retention left open history published");
            await PickSnapshot(1);
            Check((await Ready()).Profile.Hash == first.Hash, "historical snapshot chosen");
            Drop(_fixture);
            await Ready();
            Check((await _scheduler.MaintainFeedAsync(feed.Id)).Snapshots == 1, "retention can reclaim after viewer releases snapshot");
            Passed.Add("Latest and historical verified snapshots, concurrent refresh, retention before and after disposing the viewer lease");
        }

        private async Task PickSnapshot(int index)
        {
            await Until(() => Find<Button>(_viewer, "ViewerOpenSnapshot").Enabled, "snapshot button ready");
            long previous = Field<long>(_viewer, "_generation");
            var inspect = Inspect();
            Click(_viewer, "ViewerOpenSnapshot");
            await inspect;
            await Until(() => Field<long>(_viewer, "_generation") != previous, "snapshot opening started");
            async Task Inspect()
            {
                await Task.Yield();
                Form? dialog = null;
                await Until(() => (dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(item => item.Name == "ViewerSnapshotPicker")) is not null,
                    "snapshot picker opens");
                try
                {
                    var history = Find<ComboBox>(dialog!, "ViewerSnapshotHistory");
                    await Until(() => history.Items.Count > index, "snapshot options loaded");
                    history.SelectedIndex = index;
                    Click(dialog!, "ViewerUseSnapshot");
                }
                finally { if (dialog is { DialogResult: DialogResult.None }) dialog.Close(); }
            }
        }

        private async Task ReplacementAndErrors()
        {
            string bad = Path.Combine(_root, "invalid.xml");
            await File.WriteAllTextAsync(bad, "<unclosed>");
            Drop(bad);
            await Until(() => Status().Contains("neplatné", StringComparison.Ordinal), "malformed XML reported");
            string singleton = Path.Combine(_root, "jeden.xml");
            await File.WriteAllTextAsync(singleton, "<sample><value>one</value></sample>");
            Drop(_fixture);
            Click(_viewer, "ViewerCancel");
            Drop(singleton);
            var document = await Ready();
            Check(document.SourcePrefix.Contains("one") && Find<ComboBox>(_viewer, "ViewerRecordPath").Items.Count == 0,
                "new document wins canceled open and has source without records");
            Tabs().SelectedIndex = 2;
            Check(Find<RichTextBox>(_viewer, "ViewerXmlText").Text.Contains("<sample>"), "source visible without candidates");
            Passed.Add("Malformed XML recovery, cancellation and rapid replacement, document without repeated records");
        }

        private async Task Measure(string large)
        {
            Tabs().SelectedIndex = 0;
            var watch = Stopwatch.StartNew();
            int ticks = 0;
            using var heartbeat = new System.Windows.Forms.Timer { Interval = 100 };
            heartbeat.Tick += (_, _) => ticks++;
            heartbeat.Start();
            Drop(large);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(12));
            while (Current() is null && !Field<Task>(_viewer, "_opening").IsCompleted) await Task.Delay(50, timeout.Token);
            var document = Current() ?? throw new InvalidOperationException(Status());
            var grid = Grid(_viewer, "ViewerTable");
            await Until(() => grid.RowCount > 0, "initial large-feed page");
            double open = watch.Elapsed.TotalSeconds;
            await Until(() => Find<Button>(_viewer, "ViewerLast").Enabled, "large feed seek available");
            watch.Restart();
            Click(_viewer, "ViewerLast");
            var count = Field<PathStatistics>(_viewer, "_record").Occurrences;
            await Until(() => Ordinal() == count.ToString(), "last large-feed record");
            double last = watch.Elapsed.TotalMilliseconds;
            using var process = Process.GetCurrentProcess();
            Check(ticks > 0 && document.Profile.Bytes == new FileInfo(large).Length, "large source and UI heartbeat");
            Measurement = new
            {
                SourceBytes = document.Profile.Bytes, document.Profile.Nodes, document.Profile.Paths, Records = count,
                OpenSeconds = open, LastRecordMilliseconds = last, ShellPeakBytes = process.PeakWorkingSet64,
                document.Profile.WorkerPeakBytes, document.CacheBytes, UiTicks100ms = ticks
            };
            Passed.Add("One resident reference feed, measured open, last-record seek and process memory");
        }

        private async Task Shutdown()
        {
            Drop(await CreateCancellationFixture());
            var open = Field<Task>(_viewer, "_opening");
            await Until(() => Field<WorkerProgress?>(_viewer, "_workerProgress") is { ParsedBytes: > 0 } &&
                !open.IsCompleted, "worker parsing when shutdown starts");
            Check(!open.IsCompleted, "actual viewer operation pending");
            await _module.ShutdownAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(25));
            Check(open.IsCompleted && !Directory.EnumerateFiles(Path.Combine(_moduleRoot, "viewer")).Any(), "viewer files released on shutdown");
            Passed.Add("Module shutdown joins pending opening and removes owned temporary files");
        }

        private async Task<string> CreateCancellationFixture()
        {
            string input = Path.Combine(_root, "zruseni-analyzy.xml");
            await Task.Run(() =>
            {
                using var writer = File.CreateText(input);
                writer.Write("<fixture>");
                string value = "<row number=\"012345\"><value>" + new string('a', 96) + "</value></row>";
                for (int i = 0; i < 85_000; i++) writer.Write(value);
                writer.Write("</fixture>");
            });
            return input;
        }

        private async Task<ViewerDocument> Ready()
        {
            await Until(() => Field<Task>(_viewer, "_opening").IsCompleted &&
                (Current() is not null || !Status().StartsWith("Otevírám", StringComparison.Ordinal)), "document ready");
            return Current() ?? throw new InvalidOperationException(Status());
        }

        private ViewerDocument? Current() => Field<ViewerDocument?>(_viewer, "_current");
        private string Status() => Find<Label>(_viewer, "ViewerStatus").Text;
        private string Ordinal() => Find<TextBox>(_viewer, "ViewerOrdinal").Text;
        private TabControl Tabs() => Find<TabControl>(_viewer, "ViewerTabs");

        private void Drop(string path)
        {
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            typeof(Control).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(_viewer, [new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy)]);
        }

        private async Task Capture(string name)
        {
            if (Environment.GetEnvironmentVariable("RADIMHUB_F3_SCREENSHOTS") != "1") return;
            shell.Refresh();
            await Task.Delay(100);
            var directory = Path.Combine(output, "screenshots");
            Directory.CreateDirectory(directory);
            using var bitmap = new Bitmap(shell.ClientSize.Width, shell.ClientSize.Height);
            using var graphics = Graphics.FromImage(bitmap);
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(shell.Handle, dc, 3), "capture published viewer"); }
            finally { graphics.ReleaseHdc(dc); }
            bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
            Images.Add(name + ".png");
        }

        private static IEnumerable<TreeNode> TreeNodes(TreeNode root) =>
            new[] { root }.Concat(root.Nodes.Cast<TreeNode>().SelectMany(TreeNodes));

        private static async Task RequireCode(Func<Task<ViewerDocument>> action, string code)
        {
            try { using var result = await action(); throw new InvalidOperationException("Expected source rejection"); }
            catch (AcquisitionException error) when (error.Message == code) { }
        }

        private static string Fixture()
        {
            var text = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<katalog xmlns:m=\"urn:sample:metadata\">\n<poznamka>Ukázková data pro vizuální ověření.</poznamka>\n");
            for (int i = 1; i <= 64; i++)
            {
                string group = i == 2 ? "" : "<skupina>Modely</skupina>";
                text.AppendLine($"""<polozka stav="{(i % 3 == 0 ? "test" : "aktivní")}" m:typ="vzorek"><kod>{i:D6}</kod><nazev>  Ukázková položka {i:D2}  </nazev>{group}<varianty><varianta id="{i:D3}">Základ</varianta><varianta id="{i:D3}-B">Rozšířená</varianta></varianty><vlastnosti><barva>jantarová</barva><m:em>Ukázka</m:em></vlastnosti></polozka>""");
            }
            text.Replace("<nazev>  Ukázková položka 64  </nazev>", "<nazev>" + new string('x', 7000) + "</nazev>");
            return text.Append("</katalog>").ToString();
        }
    }
}
