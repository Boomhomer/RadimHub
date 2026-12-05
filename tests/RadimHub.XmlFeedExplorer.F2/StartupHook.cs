using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    public static void Initialize()
    {
        // SPB-08: since RH-050 the Shell composes storage, startup recovery and migrations before a journey takes over.
        // A journey therefore runs only against an isolated data root, never against the profile of the signed-in user.
        if (Environment.GetEnvironmentVariables().Keys.Cast<string>().Any(name =>
                name.StartsWith("RADIMHUB_", StringComparison.Ordinal) && name != "RADIMHUB_ISOLATED_ROOT"))
        {
            string? isolated = Environment.GetEnvironmentVariable("RADIMHUB_ISOLATED_ROOT");
            if (string.IsNullOrWhiteSpace(isolated) || !Path.IsPathFullyQualified(isolated))
            {
                Console.Error.WriteLine("RADIMHUB_ISOLATED_ROOT must name an absolute isolated data root.");
                Environment.Exit(3);
            }
            AppContext.SetData("RadimHub.IsolatedDataRoot", new HubPaths(isolated));
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_H1")))
        {
            Application.Idle += BeginH1;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_UX5B")))
        {
            Application.Idle += BeginWorkQueue;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_V6A")))
        {
            Application.Idle += BeginValueLengths;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_V6B")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_V6C")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_V6C_FINAL")))
        {
            Application.Idle += BeginOverflow;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_UX005")))
        {
            Application.Idle += BeginUpdateSplit;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_G62_EVIDENCE")))
        {Application.Idle+=BeginG62;return;}
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_G4151_EVIDENCE")))
        {Application.Idle+=BeginG4151;return;}
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_G45_EVIDENCE")))
        {Application.Idle+=BeginEnrichmentExportJourney;return;}
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_G3_HISTORY_EVIDENCE")))
        {
            Application.Idle += BeginHistoryJourney;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_G31_EVIDENCE")))
        {
            Application.Idle += BeginStructureJourney;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_G2_EVIDENCE")))
        {
            Application.Idle += BeginQualityJourney;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_G1_EVIDENCE")))
        {
            Application.Idle += BeginComparisonJourney;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F62_EVIDENCE")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F61_EVIDENCE")))
        {
            Application.Idle += BeginUnitJourney;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F6_EVIDENCE")))
        {
            Application.Idle += BeginPolish;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F51_EVIDENCE")))
        {
            Application.Idle += BeginSearchHardening;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F5_EVIDENCE")))
        {
            Application.Idle += BeginSearch;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F4_EVIDENCE")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F41_EVIDENCE")))
        {
            Application.Idle += BeginMapping;
            return;
        }
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F31_EVIDENCE")) ||
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F3_EVIDENCE")))
            Application.Idle += BeginViewer;
        else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F21_EVIDENCE")))
            Application.Idle += BeginHardening;
        else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RADIMHUB_F2_EVIDENCE")))
            Application.Idle += Begin;
    }

    private static async void Begin(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell) return;
        Application.Idle -= Begin;
        Control.CheckForIllegalCrossThreadCalls = true;
        var root = Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_F2_EVIDENCE")!);
        var session = Path.Combine(root, "session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(session);
        var diagnostics = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Record(object? _, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs args)
        {
            var error = args.Exception;
            if (error.StackTrace is not string stack || diagnostics.Count >= 40 ||
                !(stack.Contains(".ConfigureFeed", StringComparison.Ordinal) || stack.Contains(".FeedDetail.Load", StringComparison.Ordinal))) return;
            diagnostics.Enqueue(error.GetType().Name + Environment.NewLine + stack);
        }
        AppDomain.CurrentDomain.FirstChanceException += Record;
        try
        {
            var test = new LibraryJourney(shell, root, session);
            await test.Run();
            File.WriteAllText(Path.Combine(root, "result.json"), JsonSerializer.Serialize(new
            {
                Process = Environment.ProcessPath, Build = typeof(MainForm).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                shell.DeviceDpi, Tests = test.Passed, Images = test.Images
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(root, "failed.txt"), error + Environment.NewLine + string.Join(Environment.NewLine, diagnostics));
            Environment.ExitCode = 1;
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= Record;
            shell.Close();
        }
    }

    private sealed class LibraryJourney(MainForm shell, string output, string session)
    {
        private const string ModuleId = "XmlFeedExplorer";
        private const string Records = "/Element:0:4:feed/Element:0:4:item";
        private const string SecretMarker = "TEST-F2-PRIVATE-TOKEN";
        public List<string> Passed { get; } = [];
        public List<string> Images { get; } = [];
        private FeedCatalog _catalog = null!;
        private UpdateScheduler _scheduler = null!;
        private Control _view = null!;
        private string _moduleRoot = "", _sample = "", _backup = "", _changing = "", _archivedSource = "";
        private Guid _catalogue, _reviewFeed, _archive, _broken, _newId;

        public async Task Run()
        {
            await Open();
            await GroupCrud();
            await RegistrationAndEditing();
            await ApproveSource();
            await UpdateOperations();
            await ReviewAndRetention();
            await RemovalAndLayout();
        }

        private async Task Open()
        {
            var paths = new HubPaths(session);
            _moduleRoot = paths.ModuleDirectory(ModuleId);
            var host = Field<ModuleHost>(shell, "_host");
            SetField(host, "_paths", paths);
            var store = new ShellSettingsStore(paths.ShellDirectory);
            store.Load();
            SetField(shell, "_settingsStore", store);
            var fixtures = Path.Combine(session, "Ukázková data");
            Directory.CreateDirectory(fixtures);
            _sample = Path.Combine(fixtures, "produkty.xml");
            _backup = Path.Combine(fixtures, "produkty-zaloha.xml");
            _changing = Path.Combine(fixtures, "sortiment.xml");
            _archivedSource = Path.Combine(fixtures, "archiv.xml");
            await File.WriteAllTextAsync(_sample, Xml("name"));
            await File.WriteAllTextAsync(_backup, Xml("name"));
            await File.WriteAllTextAsync(_changing, Xml("name"));
            await File.WriteAllTextAsync(_archivedSource, Xml("archived"));
            await Task.Run(() =>
            {
                _catalog = new FeedCatalog(_moduleRoot);
                var groups = new[] { new FeedGroup(Guid.NewGuid(), "Katalogy"), new FeedGroup(Guid.NewGuid(), "Kontrolní feedy") };
                foreach (var group in groups) _catalog.SaveGroup(group);
                Guid Save(string name, string path, Guid[] members, UpdatePolicy? policy = null)
                {
                    var feed = new Feed(Guid.NewGuid(), name, [new(Guid.NewGuid(), SourceKind.File, path)], members,
                        "Izolovaný ukázkový XML feed připravený pro vizuální kontrolu F2.");
                    _catalog.ConfigureFeed(feed, policy ?? new(new(IndexMode.Structural, Records)), null);
                    return feed.Id;
                }
                _catalogue = Save("Produkty – ukázkový katalog", _sample, [groups[0].Id], new(new(IndexMode.Structural, Records),
                    UpdateTrigger.Interval, Automatic: true, IntervalMinutes: 525600, MinimumSeconds: 30, Retries: 0));
                _reviewFeed = Save("Sortiment – kontrola změn", _changing, [groups[0].Id, groups[1].Id],
                    new(new(IndexMode.Structural, Records), Retention: new(1)));
                _archive = Save("Archiv – ukázkový zdroj", _archivedSource, []);
                _broken = Save("Nedostupný – ukázkový zdroj", Path.Combine(fixtures, "chybejici.xml"), [groups[1].Id],
                    new(new(IndexMode.Structural, Records), Retries: 0));
            });
            shell.WindowState = FormWindowState.Normal;
            shell.Location = new(45, 45);
            shell.ClientSize = new(1280, 800);
            shell.SetTheme(HubTheme.Dark);
            shell.OpenModule(ModuleId);
            var modules = Field<Dictionary<string, IModule>>(host, "_modules");
            _view = modules[ModuleId].Screen;
            Click(_view, "NavigateLibrary");
            await Until(() => Grid(_view, "FeedLibraryGrid").RowCount == 4, "first library snapshot");
            _scheduler = Field<UpdateScheduler>(_view, "_scheduler");
            Check(_catalog.ReadLibrary().Feeds.All(feed => feed.Policy.Definition.Mode == IndexMode.Structural), "real library modes");
        }

        private async Task GroupCrud()
        {
            await Modal("FeedGroupManager", () => Click(_view, "ManageGroups"), async group =>
            {
                var names = Find<TextBox>(group, "GroupName");
                var grid = Grid(group, "GroupList");
                names.Text = "Zkouška skupiny";
                Click(group, "CreateGroup");
                await Until(() => grid.RowCount == 3 && grid.SelectedRows.Count == 1, "group created");
                names.Text = "Importované ukázky";
                Click(group, "RenameGroup");
                await Until(() => HasRow(grid, 0, "Importované ukázky"), "group renamed");
                await Capture(group, "03-sprava-skupin-light");
                await Confirm("Odstranit skupinu", () => Click(group, "DeleteGroup"));
                await Until(() => grid.RowCount == 2, "group removed");
                Click(group, "CloseGroupManager");
            }, HubTheme.Light);
            var groupFilter = Find<ComboBox>(_view, "FilterGroup");
            groupFilter.SelectedIndex = 1;
            await Until(() => Grid(_view, "FeedLibraryGrid").RowCount == 1, "ungrouped filter");
            string settings = Path.Combine(_moduleRoot, "workspace.json");
            await Until(() => File.Exists(settings) && File.ReadAllText(settings).Contains("\"group\":\"ungrouped\"", StringComparison.Ordinal),
                "the selected group is persisted in the existing workspace");
            groupFilter.SelectedIndex = 0;
            Passed.Add("Group creation, rename and deletion, counts and group filter");
        }

        private async Task RegistrationAndEditing()
        {
            await Modal("RegisterFeed", () => Click(_view, "AddFeed"), async dialog =>
            {
                Find<TextBox>(dialog, "FeedName").Text = "Import – ukázkový feed";
                Find<TextBox>(dialog, "FeedDescription").Text = "Lokální XML se záložním zdrojem.";
                Find<CheckedListBox>(dialog, "FeedGroups").SetItemChecked(0, true);
                await Capture(dialog, "04-registrace-dark");
                SelectTab(dialog, "FeedEditorTabs", "Zdroje");
                await AddFile(dialog, _sample);
                await AddFile(dialog, _backup);
                SelectRow(Grid(dialog, "EditSources"), 1);
                Click(dialog, "SourceUp");
                SelectTab(dialog, "FeedEditorTabs", "Indexace");
                Find<ComboBox>(dialog, "IndexMode").SelectedItem = IndexMode.Semantic;
                await Confirm("Politika feedu", () => Click(dialog, "SaveFeed"));
                Check(dialog.Visible, "semantic mode requires confirmed mapping");
                Find<ComboBox>(dialog, "IndexMode").SelectedItem = IndexMode.Selective;
                await Confirm("Politika feedu", () => Click(dialog, "SaveFeed"));
                Check(dialog.Visible, "selective mode requires a path");
                Find<TextBox>(dialog, "RecordPath").Text = Records;
                Find<TextBox>(dialog, "SelectivePaths").Text = Records + "/Element:0:4:name";
                SelectTab(dialog, "FeedEditorTabs", "Aktualizace");
                var first = Descendants(dialog).OfType<CheckBox>().Single(box => box.Text == "Povolit automatické aktualizace");
                first.Checked = true;
                Descendants(dialog).OfType<CheckBox>().Single(box => box.Text == "V pravidelném intervalu").Checked = true;
                Find<NumericUpDown>(dialog, "UpdateInterval").Value = 180;
                Find<NumericUpDown>(dialog, "UpdateRetries").Value = 1;
                await Capture(dialog, "05-politika-aktualizaci-dark");
                first.Checked = false;
                Click(dialog, "SaveAndCheck");
                Check(dialog.DialogResult == DialogResult.OK, "valid registration draft accepted");
            }, HubTheme.Dark);
            try { await Until(() => HasRow(Grid(_view, "FeedLibraryGrid"), 1, "Import – ukázkový feed"), "new feed shown"); }
            catch (TimeoutException error) { throw new TimeoutException(error.Message + " · " + Find<Label>(_view, "LibraryMessage").Text, error); }
            var registered = _catalog.ReadLibrary().Feeds.Single(item => item.Name == "Import – ukázkový feed");
            _newId = registered.Id;
            await Until(() => _catalog.UpdateHistory(_newId).Any(attempt => attempt is { Operation: UpdateOperation.Check, Ended: not null }), "save and check");
            Check(registered.Sources[0].Location == _backup && registered.Groups.Length == 1 &&
                registered.Policy is { IntervalMinutes: 180, Retries: 1 } && registered.Policy.Definition.Mode == IndexMode.Selective, "saved draft");
            var primary = registered.Sources[0].Id;
            await Detail("Import – ukázkový feed", async detail =>
            {
                var edit=detail;
                Find<TextBox>(edit, "FeedName").Text = "Import – doplněné zdroje";
                SelectTab(edit, "FeedDetailTabs", "Zdroje");
                var grid = Grid(edit, "FeedDetailSources");
                SelectRow(grid, 1);
                Click(edit, "RemoveSource");
                SelectRow(grid, 0);
                await Modal("SourceEditor", () => Click(edit, "EditSource"), source =>
                {
                    Find<TextBox>(source, "SourceLocation").Text = _sample;
                    Click(source, "SaveSource");
                    return Task.CompletedTask;
                });
                await Modal("SourceEditor", () => Click(edit, "AddSource"), source =>
                {
                    Find<ComboBox>(source, "SourceKind").SelectedIndex = (int)SourceKind.Http;
                    Find<TextBox>(source, "SourceLocation").Text = "https://example.invalid/test.xml";
                    var tabs = Descendants(source).OfType<TabControl>().Single();
                    tabs.SelectedIndex = 1;
                    Find<ComboBox>(source, "Authentication").SelectedIndex = (int)Authentication.Bearer;
                    var token = Find<TextBox>(source, "SourceToken");
                    token.Text = SecretMarker;
                    Check(token.UseSystemPasswordChar, "masked input");
                    Click(source, "SaveSource");
                    return Task.CompletedTask;
                });
                Click(edit,"SaveFeedChanges");
                await Until(()=>_catalog.Load(_newId).Definition.Name=="Import – doplněné zdroje" &&
                    Find<Button>(edit,"SaveFeedChanges").Enabled,"edited detail saved");
                Find<Button>(edit,"FeedDetailOperations").ContextMenuStrip!.Items[1].PerformClick();
                await Until(()=>Find<Button>(edit,"SaveFeedChanges").Enabled,"queued after detail save");
                Click(edit,"CloseFeedDetail");
            });
            await Until(() => _catalog.Load(_newId).Definition.Name == "Import – doplněné zdroje", "edit saved");
            await Until(() => _catalog.ActiveGeneration(_newId) is not null, "save and update");
            var updated = _catalog.Load(_newId).Definition;
            Check(updated.Id == _newId && updated.Sources[0].Id == primary && updated.Sources[0].Location == _sample &&
                updated.Sources[1] is { ApprovalRequired: true, SecretId: not null } &&
                !_catalog.Export(true).Contains(SecretMarker, StringComparison.Ordinal), "stable registration, reapproval and redaction");
            Passed.Add("Registration, editing, group assignment, source ordering and stable IDs, policy validation, both post-save operations");
        }

        private async Task ApproveSource()
        {
            await Until(() => HasRow(Grid(_view, "FeedLibraryGrid"), 1, "Import – doplněné zdroje"), "edited library row");
            await Detail("Import – doplněné zdroje", async dialog =>
            {
                SelectTab(dialog, "FeedDetailTabs", "Zdroje");
                SelectRow(Grid(dialog, "FeedDetailSources"), 1);
                await Confirm("Schválení zdroje", () => Click(dialog, "ApproveSource"));
                await Until(() => !_catalog.Load(_newId).Definition.Sources[1].ApprovalRequired, "explicit B1 approval");
                await Until(() => Descendants(dialog).Any(control => control.Text == "Konfigurace zdroje byla schválena."), "source dialog refreshed");
                Click(dialog, "CloseFeedDetail");
            });
            Passed.Add("Explicit approval of protected source, masked credentials and configuration export");
        }

        private async Task UpdateOperations()
        {
            async Task<UpdateAttempt> Run(Guid feed, UpdateOperation op) =>
                await _scheduler.Enqueue(new([feed]), op).Single().Completion.WaitAsync(TimeSpan.FromSeconds(25));
            Check((await Run(_catalogue, UpdateOperation.IfChanged)).State is UpdateState.Current or UpdateState.Unchanged, "catalogue indexing");
            Check((await Run(_broken, UpdateOperation.Check)).State == UpdateState.Unavailable, "unavailable fixture");
            await Until(() => Find<Button>(_view, "FeedOperations").Enabled, "operation menu");
            var grid = Grid(_view, "FeedLibraryGrid");
            SelectByName(grid, "Produkty – ukázkový katalog");
            foreach (var (op, expected) in new (UpdateOperation, UpdateState)[]
                { (UpdateOperation.Check, UpdateState.Unchanged), (UpdateOperation.Fetch, UpdateState.Unchanged),
                  (UpdateOperation.Reindex, UpdateState.Current), (UpdateOperation.Full, UpdateState.Current) })
            {
                var before = _catalog.UpdateHistory(_catalogue).Select(attempt => attempt.Id).ToHashSet();
                RunMenu(grid, 2, op);
                await Until(() => _catalog.UpdateHistory(_catalogue).Any(attempt => !before.Contains(attempt.Id) &&
                    attempt.Operation == op && attempt.State == expected && attempt.Ended is not null), $"UI {op} completed");
                await Until(() => Find<Button>(_view, "FeedOperations").Enabled, "operation menu re-enabled");
            }
            var groups = Find<ComboBox>(_view, "FilterGroup");
            groups.SelectedIndex = Enumerable.Range(0, groups.Items.Count)
                .Single(index => groups.GetItemText(groups.Items[index])?.StartsWith("Katalogy (", StringComparison.Ordinal) == true);
            Guid groupId = _catalog.LoadGroups().Single(group => group.Name == "Katalogy").Id;
            var groupIds = _catalog.ReadLibrary().Feeds.Where(feed => feed.Groups.Contains(groupId)).Select(feed => feed.Id).ToArray();
            await VerifyScope(3, groupIds);
            groups.SelectedIndex = 0;
            await VerifyScope(4, _catalog.ReadFeedNames().Keys.ToArray());

            async Task VerifyScope(int menuIndex, Guid[] feeds)
            {
                var before = _catalog.RecentUpdates().Select(item => item.Attempt.Id).ToHashSet();
                RunMenu(grid, menuIndex, UpdateOperation.Check);
                await Until(() => _catalog.RecentUpdates()
                    .Count(item => item.Attempt.Operation == UpdateOperation.Check && !before.Contains(item.Attempt.Id) &&
                        feeds.Contains(item.Attempt.Feed)) == feeds.Length, "scope " + menuIndex);
                await Until(() => Find<Button>(_view, "FeedOperations").Enabled, "scope menu re-enabled");
            }
            using var pause = new ManualResetEventSlim();
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Hold(UpdateProgress progress)
            {
                if (progress.Feed != _catalogue || progress.Stage != "Index") return;
                started.TrySetResult();
                pause.Wait(TimeSpan.FromSeconds(20));
            }
            _scheduler.Progress += Hold;
            try
            {
                var previous = _catalog.ActiveGeneration(_catalogue);
                SelectByName(grid, "Produkty – ukázkový katalog");
                RunMenu(grid, 2, UpdateOperation.Full);
                await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var waiting = _scheduler.Enqueue(new([_archive]), UpdateOperation.IfChanged).Single();
                Click(_view, "NavigateTasks");
                var queue = Grid(_view, "UpdateQueue");
                await Until(() => queue.RowCount == 2 && HasRow(queue, 3, "Vytváření indexu"), "active stage and pending row");
                Check(Field<TaskService>(shell, "_tasks").Snapshot.Any(job => job.ModuleId == ModuleId && job.State == WorkState.Running &&
                    job.Name.Contains("Vytvořit celý index", StringComparison.Ordinal)), "Shell task tracks scheduler ticket");
                await Capture(shell, "09-ulohy-dark");
                SelectByName(queue, "Archiv – ukázkový zdroj");
                Click(_view, "CancelUpdate");
                Check((await waiting.Completion.WaitAsync(TimeSpan.FromSeconds(10))).State == UpdateState.Canceled, "UI canceled actual pending ticket");
                SelectByName(queue, "Produkty – ukázkový katalog");
                await Until(() => Find<Button>(_view, "CancelUpdate").Enabled, "cancel enabled");
                Click(_view, "CancelUpdate");
                await Until(() => Descendants(_view).Any(control => control.Text == "Požadavek na zrušení byl předán."), "actual running cancel requested");
                pause.Set();
                await Until(() => _catalog.UpdateHistory(_catalogue).First().State == UpdateState.Canceled, "running canceled");
                await Until(() => Field<TaskService>(shell, "_tasks").Snapshot.Any(job => job.ModuleId == ModuleId &&
                    job.State == WorkState.Canceled && job.Name.Contains("Vytvořit celý index", StringComparison.Ordinal)), "Shell tracks actual cancellation");
                Check(_catalog.ActiveGeneration(_catalogue) == previous, "cancellation preserved active index");
            }
            finally { pause.Set(); _scheduler.Progress -= Hold; }
            Click(_view, "NavigateLibrary");
            Passed.Add("Manual Check, Fetch, Reindex and Full via library, group and all-feed scopes, actual queue/stage, Shell tracking and cancellation");
        }

        private async Task ReviewAndRetention()
        {
            async Task<UpdateAttempt> Run() => await _scheduler.Enqueue(new([_reviewFeed]), UpdateOperation.IfChanged)
                .Single().Completion.WaitAsync(TimeSpan.FromSeconds(25));
            var first = await Run();
            Check(first is { State: UpdateState.Current, ResultGeneration: not null }, "active index for review");
            using var pin = _catalog.OpenNavigation(new([_reviewFeed]));
            await File.WriteAllTextAsync(_changing, Xml("label"));
            var rejected = await Run();
            Check(rejected is { State: UpdateState.Review, Difference: Severity.Review, Candidate: not null }, "real candidate review");
            await Detail("Sortiment – kontrola změn", async dialog =>
            {
                SelectTab(dialog, "FeedDetailTabs", "Aktualizace");
                await Capture(dialog, "07-review-light");
                await Confirm("Odmítnout kandidáta", () => Click(dialog, "RejectReview"));
                await Until(() => _catalog.UpdateHistory(_reviewFeed).Any(attempt => attempt.Id == rejected.Id && attempt.Diagnostic == "ReviewRejected"),
                    "rejected audit");
                await Until(() => Find<Button>(dialog, "CloseFeedDetail").Enabled, "close rejected detail");
                Click(dialog, "CloseFeedDetail");
            }, HubTheme.Light);
            Check(_catalog.ActiveGeneration(_reviewFeed) == first.ResultGeneration, "rejection preserved active");
            try { await _scheduler.AcceptReviewAsync(rejected.Id); throw new Exception("rejected candidate activated"); }
            catch (InvalidOperationException error) when (error.Message == "ReviewRequired") { }
            var accepted = await Run();
            Check(accepted.State == UpdateState.Review, "a subsequent manual run allows a new review");
            await Detail("Sortiment – kontrola změn", async dialog =>
            {
                await Capture(dialog, "06-detail-dark");
                SelectTab(dialog, "FeedDetailTabs", "Aktualizace");
                await Confirm("Schválit kandidáta", () => Click(dialog, "AcceptReview"));
                await Until(() => _catalog.ActiveGeneration(_reviewFeed) == accepted.Candidate &&
                    Descendants(dialog).Any(control => control.Text == "Kandidát byl schválen a aktivován."), "explicit reviewed activation");
                SelectTab(dialog, "FeedDetailTabs", "Historie");
                var history = Grid(dialog, "AttemptHistory");
                Check(history.RowCount == _catalog.UpdateHistory(_reviewFeed, 80).Count, "attempts visible");
                await Capture(dialog, "08-historie-dark");
                SelectRow(history, 0);
                await Modal("Podrobnosti aktualizace", () => Click(dialog, "OpenHistoryEntry"), audit =>
                {
                    IDataObject? clipboard = Clipboard.GetDataObject();
                    try
                    {
                        Click(audit, "CopyDiagnostics");
                        string report = Clipboard.GetText();
                        Check(report.Contains("SHA-256") && report.Contains("Kandidátní generace") &&
                            !report.Contains(SecretMarker, StringComparison.Ordinal), "sanitized real diagnostics");
                    }
                    finally
                    {
                        if (clipboard is null) Clipboard.Clear();
                        else Clipboard.SetDataObject(clipboard, copy: true);
                    }
                    Click(audit, "CloseDiagnostics");
                    return Task.CompletedTask;
                });
                SelectTab(dialog, "FeedDetailTabs", "Úložiště");
                await Confirm("Retenční úklid", () => Click(dialog, "RunMaintenance"));
                await Until(() => _catalog.ReadGeneration(_reviewFeed, rejected.Candidate!.Value)?.State == "Deleted" &&
                    Descendants(dialog).Any(control => control.Text.StartsWith("Úklid dokončen.", StringComparison.Ordinal)), "retention removed rejected candidate");
                Check(_catalog.ReadGeneration(_reviewFeed, first.ResultGeneration!.Value)?.State == "Retired" &&
                    _catalog.ReadStorage(_reviewFeed).Pinned == 1, "retention spared pin");
                Click(dialog, "CloseFeedDetail");
            }, HubTheme.Dark);
            Passed.Add("Actual review, audit history and clipboard, rejection, activation, retention of pinned and active generations");
        }

        private async Task RemovalAndLayout()
        {
            var grid = Grid(_view, "FeedLibraryGrid");
            SelectByName(grid, "Archiv – ukázkový zdroj");
            await Until(() => Find<Button>(_view, "OpenFeedDetail").Enabled, "library available after closing detail");
            Click(_view, "OpenFeedDetail");
            SelectByName(grid, "Sortiment – kontrola změn");
            await Modal("FeedDetails", () => Click(_view, "OpenFeedDetail"), dialog =>
            {
                Check(dialog.Text.EndsWith("Sortiment – kontrola změn", StringComparison.Ordinal), "stale detail did not overwrite selection");
                Click(dialog, "CloseFeedDetail");
                return Task.CompletedTask;
            });
            string orphan = _catalog.Load(_archive).LastSuccess!.Hash;
            string shared = _catalog.Load(_catalogue).LastSuccess!.Hash;
            await Detail("Archiv – ukázkový zdroj", async dialog =>
            {
                await Confirm("Odstranit registraci", () => Click(dialog, "RemoveFeed"));
                await Until(() => !_catalog.ReadFeedNames().ContainsKey(_archive), "registration deleted");
            });
            await Until(() => !_catalog.ReadFeedNames().ContainsKey(_archive), "removed registry entry");
            Check(File.Exists(_archivedSource), "removal preserved original file");
            await _scheduler.MaintainFeedAsync(_reviewFeed);
            Check(!File.Exists(Path.Combine(_moduleRoot, "snapshots", orphan + ".xml")) &&
                File.Exists(Path.Combine(_moduleRoot, "snapshots", shared + ".xml")), "verified orphan cleanup preserved a shared snapshot");
            await Detail("Sortiment – kontrola změn", dialog =>
            {
                Check(!Find<Button>(dialog, "RemoveFeed").Enabled, "active generation protects removal");
                Click(dialog, "CloseFeedDetail");
                return Task.CompletedTask;
            });
            await Until(() => grid.RowCount == 4, "library after removal");
            foreach (var theme in Enum.GetValues<HubTheme>())
            {
                shell.SetTheme(theme);
                shell.ClientSize = new(840, 550);
                await Task.Delay(80);
                Check(grid.Width > 400 && grid.Height > 150 && grid.Columns.Count >= 11, $"small library layout: {theme} {grid.Size}");
                var search = Find<TextBox>(_view, "SearchFeeds");
                search.Text = "produkty.xml";
                Check(grid.RowCount == 2, "search by source");
                search.Clear();
                shell.ClientSize = new(1280, 800);
                await Capture(shell, theme == HubTheme.Light ? "01-knihovna-light" : "02-knihovna-dark");
            }
            Passed.Add("Rapid detail selection, registry removal and source preservation, active protection, source search and minimum size in both themes");
        }

        private async Task AddFile(Form edit, string path) => await Modal("SourceEditor", () => Click(edit, "AddSource"), source =>
        {
            Find<TextBox>(source, "SourceLocation").Text = path;
            Click(source, "SaveSource");
            return Task.CompletedTask;
        });

        private async Task Detail(string feed, Func<Form, Task> check, HubTheme? theme = null)
        {
            var grid = Grid(_view, "FeedLibraryGrid");
            await Until(() => HasRow(grid, 1, feed), "visible feed " + feed);
            SelectByName(grid, feed);
            await Modal("FeedDetails", () => Click(_view, "OpenFeedDetail"), async dialog =>
            {
                Check(dialog.Text.EndsWith(feed, StringComparison.Ordinal), "selected feed did not change while loading");
                await check(dialog);
            }, theme);
        }

        private async Task Modal(string name, Action open, Func<Form, Task> run, HubTheme? theme = null)
        {
            if (theme is HubTheme value) shell.SetTheme(value);
            Form? FindModal() => Application.OpenForms.Cast<Form>().LastOrDefault(item =>
                item.Visible && (item.Name == name || item.Text == name));
            var inspection = Inspect();
            open();
            await inspection;
            await Until(() => FindModal() is null, "closing modal " + name);
            async Task Inspect()
            {
                await Task.Yield();
                Form? form = null;
                try
                {
                    await Until(() => (form = FindModal()) is not null, "modal " + name);
                }
                catch (TimeoutException error)
                { throw new TimeoutException(error.Message + " · " + Find<Label>(_view, "LibraryMessage").Text, error); }
                try { await run(form!); }
                finally { if (form is { IsDisposed: false, Visible: true, DialogResult: DialogResult.None }) form.Close(); }
            }
        }

        private static async Task Confirm(string title, Action show)
        {
            var approval = Task.Run(Accept);
            show();
            await approval;
            async Task Accept()
            {
                nint window = 0;
                uint process = 0;
                nuint command = 0;
                nint button = 0;
                try
                {
                    await Until(() =>
                    {
                        window = FindWindow("#32770", title);
                        if (window == 0 || !IsWindowVisible(window)) return false;
                        GetWindowThreadProcessId(window, out process);
                        if (process != Environment.ProcessId) return false;
                        button = GetDlgItem(window, 1);
                        command = button == 0 ? 2u : 1u;
                        if (button == 0) button = GetDlgItem(window, 2);
                        return button != 0 && IsWindowVisible(button);
                    }, "confirmation " + title);
                    Check(PostMessage(window, 0x111, command, button), "confirm dialog action");
                    await Until(() => !IsWindow(window), "confirmation closed " + title);
                }
                catch
                {
                    if (window != 0 && process == Environment.ProcessId) PostMessage(window, 0x10, 0, 0);
                    throw;
                }
            }
        }

        private async Task Capture(Form window, string name)
        {
            window.Refresh();
            await Task.Delay(140);
            string destination = Path.Combine(output, "screenshots");
            Directory.CreateDirectory(destination);
            using var bitmap = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
            using var graphics = Graphics.FromImage(bitmap);
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(window.Handle, dc, 3), "print live window " + name); }
            finally { graphics.ReleaseHdc(dc); }
            string image = name + ".png";
            bitmap.Save(Path.Combine(destination, image), ImageFormat.Png);
            Images.Add(image);
        }

        private static string Xml(string field) => "<feed>" + string.Concat(Enumerable.Range(1, 12)
            .Select(index => $"<item><{field}>Ukázka {index}</{field}></item>")) + "</feed>";
    }

    private static T Field<T>(object owner, string name) => (T)owner.GetType()
        .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner)!;
    private static void SetField<T>(object owner, string name, T value) => owner.GetType()
        .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(owner, value);
    private static IEnumerable<Control> Descendants(Control root) => root.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static T Find<T>(Control root, string name) where T : Control => Descendants(root).OfType<T>().Single(item => item.Name == name);
    private static DataGridView Grid(Control root, string name) => Find<DataGridView>(root, name);
    // Akce řádků jsou v kontextových nabídkách tabulek: Click najde tlačítko, jinak položku nabídky se stejným Name.
    private static void Click(Control root, string name)
    {
        if (Descendants(root).OfType<Button>().SingleOrDefault(item => item.Name == name && item.Visible) is { } button)
        {
            Check(button.CanSelect, "button available: " + name);
            button.PerformClick();
            return;
        }
        var command = Command(root, name);
        Check(Ready(command), "command available: " + name);
        command.Enabled = true;
        command.PerformClick();
    }
    private static ToolStripItem Command(Control root, string name) => new[] { root }.Concat(Descendants(root))
        .Select(control => control.ContextMenuStrip).OfType<ContextMenuStrip>().Distinct()
        .SelectMany(menu => menu.Items.Find(name, true)).Single();
    private static bool Ready(ToolStripItem item) => item.Tag is Func<bool> ready ? ready() : item.Enabled;
    /// <summary>Tlačítko je povolené, nebo příkaz v kontextové nabídce je právě dostupný.</summary>
    private static bool Available(Control root, string name) =>
        Descendants(root).OfType<Button>().SingleOrDefault(item => item.Name == name) is { } button ? button.Enabled : Ready(Command(root, name));
    private static void SelectTab(Control root, string tabs, string caption)
    {
        var control = Find<TabControl>(root, tabs);
        control.SelectedTab = control.TabPages.Cast<TabPage>().Single(tab => tab.Text == caption);
    }
    private static void SelectByName(DataGridView grid, string name)
    {
        var row = grid.Rows.Cast<DataGridViewRow>().Single(item => Equals(item.Cells[1].Value, name));
        SelectRow(grid, row.Index);
    }
    private static void SelectRow(DataGridView grid, int index)
    {
        grid.ClearSelection();
        grid.CurrentCell = grid.Rows[index].Cells[0];
        grid.Rows[index].Selected = true;
    }
    private static bool HasRow(DataGridView grid, int column, string value) =>
        grid.Rows.Cast<DataGridViewRow>().Any(row => Equals(row.Cells[column].Value, value));
    private static void RunMenu(DataGridView grid, int scope, UpdateOperation op) =>
        ((ToolStripMenuItem)grid.ContextMenuStrip!.Items[scope switch
        { 2 => "OperationsSelected", 3 => "OperationsGroup", _ => "OperationsAll" }]!).DropDownItems[$"Run{op}"]!.PerformClick();
    private static void Check(bool valid, string reason) { if (!valid) throw new InvalidOperationException(reason); }
    private static async Task Until(Func<bool> condition, string description)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(18));
        while (!condition())
        {
            if (timeout.IsCancellationRequested) throw new TimeoutException(description);
            await Task.Delay(30);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string className, string title);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32.dll")]
    private static extern nint GetDlgItem(nint window, int id);
    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint window);
    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
