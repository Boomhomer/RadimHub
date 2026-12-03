using System.Reflection;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginWorkQueue(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle -= BeginWorkQueue;
        Control.CheckForIllegalCrossThreadCalls = true;
        var output = Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_UX5B")!);
        Directory.CreateDirectory(output);
        try
        {
            var journey = new MappingJourney(app, output);
            await journey.VerifyWorkQueue(app);
            File.WriteAllLines(Path.Combine(output, "result.txt"), journey.Passed);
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
        /// <summary>
        /// Přehled jako fronta práce (blok 5b) a životní cyklus pracovního feedu. Smyšlené feedy v izolované složce:
        /// zdroj ke schválení, neschválené mapování, selhaná aktualizace, feed bez indexu a zastaralý index.
        /// </summary>
        internal async Task VerifyWorkQueue(MainForm app)
        {
            await OpenShell();
            await BuildSearchFixture();
            var catalog = _scheduler.Catalog;
            var worker = new WorkerClient(Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe"));
            Guid approval = Guid.NewGuid(), missing = Guid.NewGuid();
            Guid delta = await Task.Run(() => catalog.ReadLibrary().Feeds.Single(feed => feed.Name == "Studio Delta · kolekce").Id);
            var store = typeof(FeedCatalog).GetMethod("StoreAttempt", BindingFlags.Instance | BindingFlags.NonPublic)!;
            await Task.Run(async () =>
            {
                catalog.SaveFeed(new(approval, "Sklad Beta · nový zdroj",
                    [new(Guid.NewGuid(), SourceKind.File, _fixture, ApprovalRequired: true)], []));
                catalog.SaveFeed(new(missing, "Sklad Gama · bez indexu", [new(Guid.NewGuid(), SourceKind.File, Path.Combine(_root, "chybi.xml"))], []));
                // Dílna Atlas: index podle mapování, mapování je jen koncept (nepotvrzené).
                var receipt = await new FeedAcquirer(catalog, worker).AcquireAsync(_otherFeed);
                var mapper = _scheduler.CreateMapping();
                var profile = await mapper.ProfileSnapshotAsync(_otherFeed, receipt.AcquisitionId!.Value);
                var record = profile.Paths.Single(path => path.Path.Kind == NodeKind.Element && path.Path.LocalName == "product");
                var name = catalog.ReadSemanticSchema().Fields.Single(field => field.Key == "name");
                var draft = catalog.SaveEditorDraft(_otherFeed, null, new(record.Path.Canonical, new(),
                    [new(name.Id, name.Name, "title", name.Category, Policy: Multiplicity.First, Type: Interpretation.Text)]), []);
                catalog.SaveUpdatePolicy(_otherFeed, new(new(IndexMode.Semantic, RevisionId: draft.RevisionId)));
                DateTimeOffset now = DateTimeOffset.UtcNow;
                // Studio Delta: poslední aktualizace selhala.
                store.Invoke(catalog, [new UpdateAttempt(Guid.NewGuid(), delta, UpdateOperation.IfChanged, now, 1, null)
                    { Ended = now.AddSeconds(1), State = UpdateState.Failed, Diagnostic = "Interrupted" }]);
                // Ateliér Orion: index odpovídá starší revizi nastavení, tedy zastaralá data.
                store.Invoke(catalog, [new UpdateAttempt(Guid.NewGuid(), _feed, UpdateOperation.IfChanged, now, 0, null)
                    { Ended = now.AddSeconds(1), State = UpdateState.Current }]);
            });

            Click(_screen, "NavigateOverview");
            string[] expected = ["Sklad Beta · nový zdroj", "Dílna Atlas · doplňky", "Studio Delta · kolekce", "Sklad Gama · bez indexu", "Ateliér Orion · svítidla"];
            await Until(() => AttentionNames().SequenceEqual(expected), "work queue ordered by what blocks work: " + string.Join(" | ", AttentionNames()));
            Check(AttentionReason(0).StartsWith("Zdroj čeká na schválení", StringComparison.Ordinal) &&
                  AttentionReason(1).StartsWith("Index podle mapování čeká na potvrzené mapování", StringComparison.Ordinal) &&
                  AttentionReason(2).StartsWith("Poslední aktualizace selhala", StringComparison.Ordinal) &&
                  AttentionReason(3).StartsWith("Bez indexu. Data zatím nebyla stažena", StringComparison.Ordinal) &&
                  AttentionReason(4).StartsWith("Zastaralá data", StringComparison.Ordinal),
                "reasons: " + string.Join(" | ", Enumerable.Range(0, 5).Select(AttentionReason)));
            Check(AttentionAction(0) == "Schválit zdroj" && AttentionAction(1) == "Otevřít mapování" && AttentionAction(2) == "Zobrazit chybu" &&
                  AttentionAction(3) == "Stáhnout a indexovat" && AttentionAction(4) == "Aktualizovat", "one recommended next step per feed");
            Check(!Find<LinkLabel>(_screen, "OverviewAttentionAll").Visible, "no overflow link for five feeds");
            await Capture(app, "01-fronta-prace");
            app.SetTheme(HubTheme.Dark);
            await Capture(app, "01b-fronta-prace-tmavy");
            app.SetTheme(HubTheme.Light);
            Passed.Add("Overview work queue lists approval, mapping, failed update, missing index and stale data with the blocking problem first");

            // Zdroj ke schválení: detail feedu na záložce Zdroje, feed se stane pracovním.
            await DriveModal(() => Click(_screen, "OverviewAttentionAction0"), "FeedDetails", async dialog =>
            {
                Check(Find<TabControl>(dialog, "FeedDetailTabs").SelectedTab?.Text == "Zdroje", "approval opens Sources tab");
                await Capture(dialog, "02-detail-zdroje");
                Click(dialog, "CloseFeedDetail");
            });
            Check(Find<ModuleNavigationItem>(_screen, "NavigateLibrary").IsSelected && WorkingName() == "Sklad Beta · nový zdroj",
                "approval step navigates to Library and sets working feed");
            // Neúspěšná aktualizace: záložka Aktualizace s diagnostikou.
            Click(_screen, "NavigateOverview");
            await Until(() => AttentionNames().Length == 5, "queue shown again");
            await DriveModal(() => Click(_screen, "OverviewAttentionAction2"), "FeedDetails", dialog =>
            {
                Check(Find<TabControl>(dialog, "FeedDetailTabs").SelectedTab?.Text == "Aktualizace", "failure opens Updates tab");
                Click(dialog, "CloseFeedDetail");
                return Task.CompletedTask;
            });
            // Mapování: sekce Mapování s předvybraným feedem.
            Click(_screen, "NavigateOverview");
            await Until(() => AttentionNames().Length == 5, "queue shown for mapping");
            Click(_screen, "OverviewAttentionAction1");
            var mappingFeeds = Grid(Field<Control>(_screen, "_mapping"), "MappingFeeds");
            await Until(() => Find<ModuleNavigationItem>(_screen, "NavigateMapping").IsSelected && SelectedText(mappingFeeds, 0) == "Dílna Atlas · doplňky",
                "mapping step preselects the feed in Mapping");
            Check(Find<Control>(_screen, "WorkingFeedBar").Visible && Find<Label>(_screen, "WorkingFeedText").Text.Contains("Dílna Atlas", StringComparison.Ordinal),
                "working feed bar in Mapping");
            await Capture(app, "03-mapovani-z-fronty");
            Passed.Add("Queue steps open feed detail on Sources and Updates and Mapping with the feed preselected");

            // Zastaralá data: zařazení aktualizace do stávající fronty bez změny pracovního feedu.
            Click(_screen, "NavigateOverview");
            await Until(() => AttentionNames().Length == 5, "queue shown for update");
            string? before = WorkingName();
            Click(_screen, "OverviewAttentionAction4");
            await Until(() => Find<Label>(_screen, "OverviewAttentionStatus").Text.Contains("aktualizace je ve frontě", StringComparison.Ordinal),
                "update queued from overview");
            Check(WorkingName() == before, "queue action keeps working feed");
            await Until(() => !AttentionNames().Contains("Ateliér Orion · svítidla") ||
                    !AttentionReason(Array.IndexOf(AttentionNames(), "Ateliér Orion · svítidla")).StartsWith("Zastaralá data", StringComparison.Ordinal),
                "stale feed leaves the stale state after update");
            await Until(() => _scheduler.Queue().Length == 0, "queued update finished");
            Passed.Add("Stale data step queues an update in the existing scheduler and the queue reflects the result");

            // Strukturální změna ke kontrole: Strukturální změny v Analýze jen pro tento feed.
            string xml = await File.ReadAllTextAsync(_fixture);
            await File.WriteAllTextAsync(_fixture, xml.Replace("</product>", "<color>Zlatá</color></product>"));
            await Task.Run(async () => await _scheduler.Enqueue(new([_feed]), UpdateOperation.IfChanged).Single().Completion);
            int orion = -1;
            await Until(() => (orion = Array.IndexOf(AttentionNames(), "Ateliér Orion · svítidla")) >= 0 &&
                    AttentionReason(orion).Contains("změny struktury", StringComparison.OrdinalIgnoreCase),
                "structure change in work queue: " + (orion >= 0 ? AttentionReason(orion) : string.Join(" | ", AttentionNames())));
            Check(AttentionAction(orion) == "Zkontrolovat strukturu", "structure next step");
            Click(_screen, $"OverviewAttentionAction{orion}");
            await Until(() => Find<ModuleNavigationItem>(_screen, "NavigateAnalysis").IsSelected && Grid(_screen, "StructureEvents").RowCount > 0 &&
                Find<Label>(_screen, "StructureScopeSummary").Text.Contains("Vybrané feedy 1", StringComparison.Ordinal),
                "structure step opens structure changes for the feed");
            await Capture(app, "05-struktura-z-fronty");
            Click(_screen, "NavigateOverview");
            Passed.Add("Structure change step opens Structural changes filtered to the feed");

            // Více než deset feedů: odkaz na úplný seznam v Knihovně se stejným pravidlem.
            Guid[] extra = Enumerable.Range(1, 7).Select(_ => Guid.NewGuid()).ToArray();
            await Task.Run(() =>
            {
                for (int i = 0; i < extra.Length; i++)
                    catalog.SaveFeed(new(extra[i], $"Sklad Z{i + 1} · bez indexu", [new(Guid.NewGuid(), SourceKind.File, Path.Combine(_root, $"z{i}.xml"))], []));
            });
            var all = Find<LinkLabel>(_screen, "OverviewAttentionAll");
            await Until(() => all.Visible && AttentionNames().Length == 10, "overflow link after ten feeds");
            int total = int.Parse(all.Text[(all.Text.LastIndexOf('(') + 1)..^1].Replace(" ", "").Replace(" ", ""));
            ActivateLink(all);
            var library = Grid(_screen, "FeedLibraryGrid");
            await Until(() => Find<ModuleNavigationItem>(_screen, "NavigateLibrary").IsSelected &&
                Find<ComboBox>(_screen, "FilterFeedState").SelectedIndex == 1 && library.RowCount == total,
                $"library attention filter shows the same {total} feeds");
            await Task.Run(() => { foreach (var id in extra) catalog.RemoveFeed(id); });
            Passed.Add($"Overview shows ten feeds and links to the same {total} feeds in the Library attention filter");

            await CheckWorkingFeedLifecycle(app, delta);
        }

        private async Task CheckWorkingFeedLifecycle(MainForm app, Guid delta)
        {
            var catalog = _scheduler.Catalog;
            var library = Grid(_screen, "FeedLibraryGrid");
            Find<ComboBox>(_screen, "FilterFeedState").SelectedIndex = 0;
            await Until(() => HasRow(library, 1, "Studio Delta · kolekce"), "delta in library");
            SelectByName(library, "Studio Delta · kolekce");
            await Until(() => WorkingName() == "Studio Delta · kolekce", "user selection sets working feed");

            // Prohlížeč nabídne snapshot pracovního feedu.
            Click(_screen, "NavigateViewer");
            var viewer = Field<Control>(_screen, "_viewer");
            await DriveModal(viewer, "ViewerOpenSnapshot", "ViewerSnapshotPicker", async dialog =>
            {
                var feeds = Find<ComboBox>(dialog, "ViewerSnapshotFeed");
                await Until(() => feeds.SelectedItem is LibraryFeed { Name: "Studio Delta · kolekce" }, "viewer preselects working feed");
                await Capture(dialog, "04-prohlizec-snapshot");
                Click(dialog, "ViewerCloseSnapshots");
            });
            Passed.Add("Viewer snapshot picker preselects the working feed");

            // Přejmenování: lišta i uložený kontext převezmou nový název.
            await Task.Run(() => catalog.SaveFeed(catalog.Load(delta).Definition with { Name = "Studio Delta · nový název" }));
            Click(_screen, "NavigateLibrary");
            await Until(() => WorkingName() == "Studio Delta · nový název", "renamed working feed");
            Click(_screen, "NavigateSearch");
            await Until(() => Find<Label>(_screen, "WorkingFeedText").Text.Contains("Studio Delta · nový název", StringComparison.Ordinal),
                "bar shows renamed feed");
            Passed.Add("Renamed working feed updates the bar");

            // Zrušení kontextu: obnovení výběru v Knihovně ho znovu nenastaví, klik na stejný řádek ano.
            Click(_screen, "ClearWorkingFeed");
            Click(_screen, "NavigateLibrary");
            await Until(() => HasRow(library, 1, "Studio Delta · nový název"), "library refreshed");
            await Task.Delay(4500); // jeden cyklus obnovy Knihovny
            var section = Field<Control>(_screen, "_library");
            section.GetType().GetMethod("RestoreFeed")!.Invoke(section, [delta]);
            await Task.Delay(300);
            Check(WorkingName() is null, "automatic restore of Library selection does not set working feed");
            int row = library.Rows.Cast<DataGridViewRow>().Single(item => Equals(item.Cells[1].Value, "Studio Delta · nový název")).Index;
            Check(library.Rows[row].Selected, "restored row selected");
            typeof(DataGridView).GetMethod("OnCellMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(library,
                [new DataGridViewCellMouseEventArgs(1, row, 4, 4, new MouseEventArgs(MouseButtons.Left, 1, 4, 4, 0))]);
            Check(WorkingName() == "Studio Delta · nový název", "click on the already selected row chooses the feed again");
            Passed.Add("Restored Library selection keeps the cleared context; clicking the same feed sets it again");

            // Odstranění: pracovní kontext zmizí a rozsah Vyhledávání se vrátí na všechny feedy.
            // Odstranit lze v detailu jen registraci bez generací, proto feed bez indexu.
            SelectByName(library, "Sklad Gama · bez indexu");
            await Until(() => WorkingName() == "Sklad Gama · bez indexu", "working feed without index");
            await DriveModal(_screen, "OpenFeedDetail", "FeedDetails", async dialog =>
            {
                await Until(() => Find<Button>(dialog, "RemoveFeed").Enabled, "remove registration available");
                var confirm = Answer("Odstranit registraci", 1);
                Click(dialog, "RemoveFeed");
                await confirm;
            });
            await Until(() => WorkingName() is null, "removed working feed cleared");
            Click(_screen, "NavigateSearch");
            Check(!Find<Control>(_screen, "WorkingFeedBar").Visible &&
                Field<Label>(Field<Control>(_screen, "_search"), "_scopeText").Text.StartsWith("Feedy:", StringComparison.Ordinal),
                "search scope back to all feeds after removal");
            Passed.Add("Removed working feed clears the context and the Search scope");
        }

        private string? WorkingName() => Field<object?>(_screen, "_workingFeed") is { } feed
            ? (string?)feed.GetType().GetProperty("Name")!.GetValue(feed) : null;

        private string[] AttentionNames()
        {
            var table = Find<TableLayoutPanel>(_screen, "OverviewAttention");
            return table.Visible ? Enumerable.Range(0, table.RowCount)
                .Select(row => Descendants(table).OfType<Label>().SingleOrDefault(label => label.Name == $"OverviewAttentionFeed{row}")?.Text ?? "")
                .ToArray() : [];
        }

        private string AttentionReason(int row) => Find<Label>(_screen, $"OverviewAttentionReason{row}").Text;
        private string AttentionAction(int row) => Find<Button>(_screen, $"OverviewAttentionAction{row}").Text;

        private static string? SelectedText(DataGridView grid, int column) =>
            grid.SelectedRows.Count == 1 ? grid.SelectedRows[0].Cells[column].Value?.ToString() : null;
    }
}
